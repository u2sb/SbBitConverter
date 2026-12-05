using Xunit;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using SbBitConverter.Tests.Models;
using SbBitConverter.Attributes;
using Sb.Extensions.System;

namespace Best.Extensions.Tests.Tests;

/// <summary>验证扩展 API 的行为与等价性：<c>View</c>/<c>ReadOnlyView</c> 与定长容器必须逐字节一致。</summary>
/// <remarks>视图包装 wire（编码后）布局的缓冲：Get 等价于容器索引器，CopyTo 等价于 ReadFromBytes，CopyFrom 等价于 WriteTo。</remarks>
public class ExtendedApiTests
{
  private static readonly BigAndSmallEndianEncodingMode[] AllModes =
  [
    BigAndSmallEndianEncodingMode.DCBA,
    BigAndSmallEndianEncodingMode.ABCD,
    BigAndSmallEndianEncodingMode.BADC,
    BigAndSmallEndianEncodingMode.CDAB
  ];

  /// <summary>确定性字节图案。</summary>
  private static byte[] Pattern(int length)
  {
    var buffer = new byte[length];
    for (var i = 0; i < length; i++)
    {
      buffer[i] = (byte)((i * 7) + 1);
    }

    return buffer;
  }

  private static Int4 MakeInt4()
  {
    var value = new Int4();
    value[0] = 0x01020304;
    value[1] = unchecked((int)0xDEADBEEF);
    value[2] = -1;
    value[3] = int.MaxValue;
    return value;
  }

  /// <summary>容器内存的本机字节副本。</summary>
  private static byte[] NativeBytes<T>(ref T value) where T : unmanaged
    => MemoryMarshal.AsBytes(MemoryMarshal.CreateSpan(ref value, 1)).ToArray();

  // TryRead 与 TryWriteTo。

  [Fact]
  public void Int4_TryRead_Succeeds_With_Exact_Buffer()
  {
    var wire = Pattern(16);

    Assert.True(Int4.TryRead(wire, out var value));
    Assert.True(value.ToByteArray().SequenceEqual(wire)); // DCBA 为默认模式，本机小端下为恒等变换。
  }

  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  [InlineData(15)]
  public void Int4_TryRead_Short_Buffer_Returns_False_Without_Throw(int length)
  {
    // 协议解析中帧长不匹配是常态，不应抛异常。
    Assert.False(Int4.TryRead(new byte[length], out var value));
    Assert.Equal(default, value);
  }

  [Fact]
  public void Int4_TryWriteTo_Succeeds_With_Exact_Span()
  {
    var value = MakeInt4();
    var span = new byte[16];

    Assert.True(value.TryWriteTo(span));
    Assert.True(span.SequenceEqual(value.ToByteArray()));
  }

  [Theory]
  [InlineData(0)]
  [InlineData(15)]
  public void Int4_TryWriteTo_Short_Span_Returns_False_Without_Throw(int length)
  {
    Assert.False(MakeInt4().TryWriteTo(new byte[length]));
  }

  [Fact]
  public void MixedStruct_TryRead_Short_Buffer_Returns_False()
  {
    var size = Unsafe.SizeOf<MixedStruct>();

    Assert.False(MixedStruct.TryRead(new byte[size - 1], out _));
    Assert.True(MixedStruct.TryRead(new byte[size], out _));
  }

  // ToPooledBytes。

  [Fact]
  public void Int4_ToPooledBytes_Carries_Payload_Length_And_Content()
  {
    var value = MakeInt4();
    using var pooled = value.ToPooledBytes();

    Assert.Equal(16, pooled.Length);
    Assert.Equal(16, pooled.Span.Length); // Length 与租借长度解耦
    Assert.True(pooled.Span.SequenceEqual(value.ToByteArray()));
  }

  [Fact]
  public void Int4_ToPooledBytes_Dispose_Is_Idempotent()
  {
    var pooled = MakeInt4().ToPooledBytes();

    pooled.Dispose();
    pooled.Dispose(); // 幂等：不会重复归还同一数组（否则会破坏池状态）

    // 释放后使用须响亮失败，而非返回垃圾数据
    Assert.Throws<ObjectDisposedException>(() => _ = pooled.Span);
  }

  [Fact]
  public void Int4_ToPooledBytes_Implicitly_Converts_To_Span()
  {
    using var pooled = MakeInt4().ToPooledBytes();
    ReadOnlySpan<byte> span = pooled;

    Assert.Equal(16, span.Length);
  }

  // 视图与容器等价。

  [Theory]
  [InlineData(BigAndSmallEndianEncodingMode.DCBA)]
  [InlineData(BigAndSmallEndianEncodingMode.ABCD)]
  [InlineData(BigAndSmallEndianEncodingMode.BADC)]
  [InlineData(BigAndSmallEndianEncodingMode.CDAB)]
  public void Int4_View_Get_Matches_Container_Indexer(BigAndSmallEndianEncodingMode mode)
  {
    var wire = Pattern(16);
    var container = new Int4(wire, mode);

    Assert.True(Int4.View.TryCreate(wire, out var view));
    Assert.True(Int4.ReadOnlyView.TryCreate(wire, out var readOnlyView));

    for (var i = 0; i < container.Length; i++)
    {
      Assert.Equal(container[i], view.Get(i, mode));
      Assert.Equal(container[i], readOnlyView.Get(i, mode));
    }
  }

  [Theory]
  [InlineData(BigAndSmallEndianEncodingMode.DCBA)]
  [InlineData(BigAndSmallEndianEncodingMode.ABCD)]
  [InlineData(BigAndSmallEndianEncodingMode.BADC)]
  [InlineData(BigAndSmallEndianEncodingMode.CDAB)]
  public void Int4_ReadOnlyView_CopyTo_Equals_Container_ReadFromBytes(BigAndSmallEndianEncodingMode mode)
  {
    var wire = Pattern(16);
    var container = new Int4(wire, mode);
    var expectedNative = NativeBytes(ref container);

    Assert.True(Int4.ReadOnlyView.TryCreate(wire, out var view));
    var actualNative = new byte[16];
    view.CopyTo(actualNative, mode);

    Assert.True(
      expectedNative.SequenceEqual(actualNative),
      $"mode={mode}\n  容器本机: {string.Join(" ", expectedNative.Select(static b => b.ToString("X2")))}\n  视图解码: {string.Join(" ", actualNative.Select(static b => b.ToString("X2")))}");
  }

  [Theory]
  [InlineData(BigAndSmallEndianEncodingMode.DCBA)]
  [InlineData(BigAndSmallEndianEncodingMode.ABCD)]
  [InlineData(BigAndSmallEndianEncodingMode.BADC)]
  [InlineData(BigAndSmallEndianEncodingMode.CDAB)]
  public void Int4_View_CopyFrom_Equals_Container_WriteTo(BigAndSmallEndianEncodingMode mode)
  {
    var container = MakeInt4();
    var nativeSource = NativeBytes(ref container);
    var expectedWire = container.ToByteArray(mode);

    var buffer = new byte[16];
    Assert.True(Int4.View.TryCreate(buffer, out var view));
    view.CopyFrom(nativeSource, mode);

    Assert.True(expectedWire.SequenceEqual(buffer), $"mode={mode}");
  }

  [Theory]
  [InlineData(BigAndSmallEndianEncodingMode.DCBA)]
  [InlineData(BigAndSmallEndianEncodingMode.ABCD)]
  [InlineData(BigAndSmallEndianEncodingMode.BADC)]
  [InlineData(BigAndSmallEndianEncodingMode.CDAB)]
  public void Int4_View_Set_Then_Get_RoundTrips(BigAndSmallEndianEncodingMode mode)
  {
    var buffer = new byte[16];
    Assert.True(Int4.View.TryCreate(buffer, out var view));

    view.Set(0, 0x01020304, mode);
    view.Set(3, -12345, mode);

    Assert.Equal(0x01020304, view.Get(0, mode));
    Assert.Equal(-12345, view.Get(3, mode));

    // 与容器读入同一缓冲的结果一致
    var container = new Int4(buffer, mode);
    Assert.Equal(container[0], view.Get(0, mode));
    Assert.Equal(container[3], view.Get(3, mode));
  }

  [Fact]
  public void Int4_View_TryCreate_Short_Buffer_Returns_False()
  {
    Assert.False(Int4.View.TryCreate(new byte[15], out _));
    Assert.False(Int4.ReadOnlyView.TryCreate(new byte[15], out _));
    Assert.True(Int4.View.TryCreate(new byte[16], out _));
    // 更长的缓冲可用（视图只取负载部分）
    Assert.True(Int4.View.TryCreate(new byte[64], out _));
  }

  [Fact]
  public void Int4_View_Get_OutOfRange_Throws()
  {
    Assert.True(Int4.View.TryCreate(new byte[16], out var view));

    // ref struct 不能被 lambda 捕获，故不能用 Assert.Throws(() => …)，只能显式 try/catch
    var getOverflowThrew = false;
    try
    {
      _ = view.Get(4);
    }
    catch (ArgumentOutOfRangeException)
    {
      getOverflowThrew = true;
    }

    var getNegativeThrew = false;
    try
    {
      _ = view.Get(-1);
    }
    catch (ArgumentOutOfRangeException)
    {
      getNegativeThrew = true;
    }

    var setOverflowThrew = false;
    try
    {
      view.Set(4, 0);
    }
    catch (ArgumentOutOfRangeException)
    {
      setOverflowThrew = true;
    }

    Assert.True(getOverflowThrew, "Get(4) 应抛 ArgumentOutOfRangeException");
    Assert.True(getNegativeThrew, "Get(-1) 应抛 ArgumentOutOfRangeException");
    Assert.True(setOverflowThrew, "Set(4, …) 应抛 ArgumentOutOfRangeException");
  }

  [Fact]
  public void Int4_View_Metadata_Matches_Model()
  {
    Assert.True(Int4.View.TryCreate(new byte[16], out var view));

    Assert.Equal(4, view.Length);
    Assert.Equal(4, view.ElementSize);
    Assert.Equal(16, view.RawBytes.Length);
    Assert.Equal(4, view.AsNativeSpan().Length);
  }

  /// <summary>readonly 数组容器同样具备扩展 API（视图包装的是字节缓冲，与容器 readonly 无关）。</summary>
  [Fact]
  public void Readonly_Array_Container_Has_Extended_Api()
  {
    var wire = Pattern(8);
    var container = new UShort4(wire);

    Assert.True(UShort4.TryRead(wire, out var parsed));
    Assert.Equal(container[0], parsed[0]);

    Assert.True(UShort4.ReadOnlyView.TryCreate(wire, out var view));
    Assert.Equal(container[2], view.Get(2));
  }

  // 结构体视图逐字段读写。

  [Fact]
  public void MixedStruct_ReadOnlyView_Fields_Match_Container()
  {
    var size = Unsafe.SizeOf<MixedStruct>();
    var wire = Pattern(size);
    var container = new MixedStruct(wire);

    Assert.True(MixedStruct.ReadOnlyView.TryCreate(wire, out var readOnlyView));
    Assert.True(MixedStruct.View.TryCreate(wire, out var view));

    Assert.Equal(container.B, readOnlyView.B);
    Assert.Equal(container.Flag, readOnlyView.Flag);
    Assert.Equal(container.S, readOnlyView.S);
    Assert.Equal(container.I, readOnlyView.I);

    Assert.Equal(container.B, view.B);
    Assert.Equal(container.I, view.I);
  }

  [Fact]
  public void MixedStruct_View_Set_Then_Read_Matches_Container()
  {
    var size = Unsafe.SizeOf<MixedStruct>();
    var buffer = new byte[size];
    Assert.True(MixedStruct.View.TryCreate(buffer, out var view));

    view.B = 0x7F;
    view.S = 0x1234;
    view.I = 0x01020304;

    // 与容器读入同一缓冲的结果一致
    var container = new MixedStruct(buffer);
    Assert.Equal(container.B, view.B);
    Assert.Equal(container.S, view.S);
    Assert.Equal(container.I, view.I);
  }

  /// <summary>
  ///   <c>MyStruct</c> 的 <c>Float3</c> 字段尺寸为 0（自定义 struct，走 <c>Unsafe.SizeOf&lt;T&gt;()</c>），
  ///   是扩展 API 里唯一需要「尺寸 0」分支的路径。
  /// </summary>
  [Fact]
  public void MyStruct_ReadOnlyView_Nested_Array_Field_Matches_Container()
  {
    var size = Unsafe.SizeOf<MyStruct>();
    var wire = Pattern(size);
    var container = new MyStruct(wire);

    Assert.True(MyStruct.ReadOnlyView.TryCreate(wire, out var view));

    for (var i = 0; i < container.Float3.Length; i++)
    {
      Assert.Equal(container.Float3[i], view.Float3[i]);
    }

    Assert.Equal(container.F1, view.F1);
  }

  [Fact]
  public void MixedStruct_View_TryCreate_Short_Buffer_Returns_False()
    => Assert.False(MixedStruct.View.TryCreate(new byte[Unsafe.SizeOf<MixedStruct>() - 1], out _));
}
