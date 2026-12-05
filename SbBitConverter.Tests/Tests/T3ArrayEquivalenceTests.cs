using Xunit;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using SbBitConverter.Tests.Models;
using SbBitConverter.Attributes;
using Sb.Extensions.System;

namespace Best.Extensions.Tests.Tests;

/// <summary>验证自定义元素容器的容器与逐元素序列化字节等价性。</summary>
/// <remarks>容器若把元素当整块翻转而逐元素路径按字段翻转，读写会不对称；该缺陷在 ABCD/BADC 下不会被发现，且 CDAB/DCBA 的变换与元素边界无关，故 4 种模式全部比较。</remarks>
public class T3ArrayEquivalenceTests
{
  private const int AnnotatedElementSize = 16; // sizeof(MyStruct)
  private const int AnnotatedCount = 3;
  private const int PlainElementSize = 8;      // sizeof(PlainElem)
  private const int PlainCount = 2;

  /// <summary>覆盖 4 种编码模式；只测 DCBA 会漏掉元素边界相关的缺陷。</summary>
  public static TheoryData<BigAndSmallEndianEncodingMode> AllModes => new()
  {
    BigAndSmallEndianEncodingMode.DCBA,
    BigAndSmallEndianEncodingMode.ABCD,
    BigAndSmallEndianEncodingMode.BADC,
    BigAndSmallEndianEncodingMode.CDAB
  };

  /// <summary>递增字节，便于失败时肉眼比对。</summary>
  private static byte[] Source(int length)
  {
    var data = new byte[length];
    for (var i = 0; i < length; i++)
    {
      data[i] = (byte)(0x10 + i);
    }

    return data;
  }

  // 已标注元素（逐字段实现）。

  /// <summary>容器自身的往返：从字节构造再写回，必须逐字节复原。</summary>
  [Theory]
  [MemberData(nameof(AllModes))]
  public void AnnotatedElement_Container_RoundTrips(BigAndSmallEndianEncodingMode mode)
  {
    var src = Source(Unsafe.SizeOf<MyStructArray3>());
    var back = new MyStructArray3(src, mode).ToByteArray(mode);

    Assert.Equal(src, back);
  }

  /// <summary>容器的整体写出必须等于逐元素各自序列化后拼接的结果。</summary>
  [Theory]
  [MemberData(nameof(AllModes))]
  public void AnnotatedElement_Container_Matches_PerElement(BigAndSmallEndianEncodingMode mode)
  {
    var src = Source(AnnotatedElementSize * AnnotatedCount);
    var actual = new MyStructArray3(src, mode).ToByteArray(mode);

    var expected = new byte[src.Length];
    for (var i = 0; i < AnnotatedCount; i++)
    {
      new MyStruct(src.AsSpan(i * AnnotatedElementSize, AnnotatedElementSize), mode)
        .ToByteArray(mode)
        .CopyTo(expected, i * AnnotatedElementSize);
    }

    Assert.Equal(Convert.ToHexString(expected), Convert.ToHexString(actual));
  }

  // 未标注元素（运行库泛型扩展）。

  /// <summary>未标注元素的容器往返：读写落到同一族泛型扩展，结果应互逆。</summary>
  [Theory]
  [MemberData(nameof(AllModes))]
  public void PlainElement_Container_RoundTrips(BigAndSmallEndianEncodingMode mode)
  {
    var src = Source(PlainElementSize * PlainCount);
    var container = new PlainElemArray2(src, mode);
    var back = container.ToByteArray(mode);

    Assert.Equal(PlainCount, container.Length);
    Assert.Equal(src, back);
  }

  // 扩展 API（View）的写通路。

  /// <summary><c>View.Set</c> 写入的结果必须与逐元素序列化一致。</summary>
  [Theory]
  [MemberData(nameof(AllModes))]
  public void AnnotatedElement_View_Set_Matches_PerElement(BigAndSmallEndianEncodingMode mode)
  {
    var buffer = new byte[AnnotatedElementSize * AnnotatedCount];
    Assert.True(MyStructArray3Ext.View.TryCreate(buffer, out var view));

    var expected = new byte[buffer.Length];
    for (var i = 0; i < AnnotatedCount; i++)
    {
      var element = new MyStruct(Source(AnnotatedElementSize), mode);
      view.Set(i, element, mode);
      element.ToByteArray(mode).CopyTo(expected, i * AnnotatedElementSize);
    }

    Assert.Equal(Convert.ToHexString(expected), Convert.ToHexString(buffer));
  }

  /// <summary><c>View.CopyTo</c>（自定义元素分支）写出的结果必须等于把缓冲内容按本机布局逐元素编码后拼接。</summary>
  /// <remarks>期望值不能取自容器整体写出，否则两条块状路径会「同错得对」而失去判定力。</remarks>
  [Theory]
  [MemberData(nameof(AllModes))]
  public void AnnotatedElement_View_CopyTo_Matches_PerElement(BigAndSmallEndianEncodingMode mode)
  {
    var src = Source(AnnotatedElementSize * AnnotatedCount);
    var destination = new byte[src.Length];
    Assert.True(MyStructArray3Ext.View.TryCreate(src, out var view));

    view.CopyTo(destination, mode);

    var native = MemoryMarshal.Cast<byte, MyStruct>(src.AsSpan());
    var expected = new byte[src.Length];
    for (var i = 0; i < AnnotatedCount; i++)
    {
      native[i].ToByteArray(mode).CopyTo(expected, i * AnnotatedElementSize);
    }

    Assert.Equal(Convert.ToHexString(expected), Convert.ToHexString(destination));
  }

  /// <summary><c>CopyFrom</c>（本机负载编码进缓冲）与 <c>CopyTo</c>（缓冲编码写出）必须互为逆运算。</summary>
  /// <remarks><c>CopyFrom</c> 走逐字段读实现，<c>CopyTo</c> 走写站点，两者不对称时会失败。</remarks>
  [Theory]
  [MemberData(nameof(AllModes))]
  public void AnnotatedElement_View_CopyFrom_Then_CopyTo_RoundTrips(BigAndSmallEndianEncodingMode mode)
  {
    var src = Source(AnnotatedElementSize * AnnotatedCount);
    var buffer = new byte[src.Length];
    var destination = new byte[src.Length];
    Assert.True(MyStructArray3Ext.View.TryCreate(buffer, out var view));

    view.CopyFrom(src, mode);
    view.CopyTo(destination, mode);

    Assert.Equal(Convert.ToHexString(src), Convert.ToHexString(destination));
  }
}
