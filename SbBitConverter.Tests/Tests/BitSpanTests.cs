using Sb.Extensions.System;
using Xunit;

namespace SbBitConverter.Tests.Tests;

/// <summary>验证 <see cref="BitSpan" />（可写位视图，LSB0）的核心契约。</summary>
/// <remarks>检查值使用硬编码绝对期望值或独立逐位参考实现，不以 API 自身 round-trip 自证。</remarks>
public class BitSpanTests
{
  #region 构造 / 属性

  [Fact]
  public void Constructor_FromSpan_LengthIsBufferBits()
  {
    var buffer = new byte[4] { 0xFF, 0x00, 0xAA, 0x55 };

    var view = new BitSpan(buffer.AsSpan());

    Assert.Equal(32, view.Length);
    Assert.Equal(0, view.StartBitOffset);
    Assert.Equal(4, view.ByteLength);
    Assert.False(view.IsEmpty);
    Assert.Equal(4, view.Span.Length);
  }

  [Fact]
  public void Constructor_WithBitCountAndOffset_Properties()
  {
    var buffer = new byte[4];

    var view = new BitSpan(buffer.AsSpan(), bitCount: 10, startBitOffset: 5);

    Assert.Equal(10, view.Length);
    Assert.Equal(5, view.StartBitOffset);
    Assert.Equal(2, view.ByteLength); // (5 + 10 + 7) >> 3 == 2
    Assert.Equal(2, view.Span.Length);
  }

  [Fact]
  public void Constructor_ZeroBitCount_IsEmpty()
  {
    var view = new BitSpan(new byte[1].AsSpan(), bitCount: 0);

    Assert.Equal(0, view.Length);
    Assert.True(view.IsEmpty);
    Assert.Equal(0, view.ByteLength);
  }

  [Fact]
  public void Constructor_NegativeBitCount_Throws()
  {
    var exception = Assert.Throws<ArgumentOutOfRangeException>(
      () => new BitSpan(new byte[1].AsSpan(), bitCount: -1));

    Assert.Equal("bitCount", exception.ParamName);
    Assert.Equal<object>(-1, exception.ActualValue);
  }

  [Theory]
  [InlineData(8)]
  [InlineData(-1)]
  public void Constructor_StartBitOffsetOutOfRange_Throws(int startBitOffset)
  {
    var exception = Assert.Throws<ArgumentOutOfRangeException>(
      () => new BitSpan(new byte[4].AsSpan(), bitCount: 8, startBitOffset: startBitOffset));

    Assert.Equal("startBitOffset", exception.ParamName);
    Assert.Equal<object>(startBitOffset, exception.ActualValue);
  }

  [Fact]
  public void Constructor_InsufficientBuffer_Throws()
  {
    var exception = Assert.Throws<ArgumentException>(
      () => new BitSpan(new byte[1].AsSpan(), bitCount: 9));

    Assert.Equal("buffer", exception.ParamName);
  }

  [Fact]
  public void Constructor_OffsetMakesBufferInsufficient_Throws()
  {
    // 2 字节 = 16 位；5 + 12 = 17 位放不下。
    var exception = Assert.Throws<ArgumentException>(
      () => new BitSpan(new byte[2].AsSpan(), bitCount: 12, startBitOffset: 5));

    Assert.Equal("buffer", exception.ParamName);
  }

  [Fact]
  public void SpanProperty_ExposesSameBuffer()
  {
    var buffer = new byte[1];
    var view = new BitSpan(buffer.AsSpan());

    view.Span[0] = 0x5A;
    buffer[0] = 0x5A; // 反向验证：同一块内存。

    Assert.Equal(0x5A, view.Span[0]);
  }

  #endregion

  #region Get / Set / indexer（LSB0 绝对期望值）

  [Fact]
  public void Set_And_Get_AbsoluteBits()
  {
    var buffer = new byte[1];
    var view = new BitSpan(buffer.AsSpan());

    view.Set(0, true);
    view.Set(7, true);
    Assert.True(view.Get(0));
    Assert.False(view.Get(1));
    Assert.True(view.Get(7));
    Assert.Equal(0x81, buffer[0]);

    view[2] = true;
    Assert.True(view[2]);
    Assert.Equal(0x85, buffer[0]);
  }

  [Fact]
  public void Set_False_ClearsOnlyThatBit()
  {
    var buffer = new byte[] { 0xFF };
    var view = new BitSpan(buffer.AsSpan());

    view.Set(3, false);

    Assert.False(view.Get(3));
    Assert.True(view.Get(2));
    Assert.True(view.Get(4));
    Assert.Equal(0xF7, buffer[0]);
  }

  [Fact]
  public void OffsetView_GetSet_UseAbsoluteBitPositions()
  {
    var buffer = new byte[2];
    var view = new BitSpan(buffer.AsSpan(), bitCount: 10, startBitOffset: 3);

    view.Set(0, true); // 绝对 bit3 置位后 buffer[0] 为 0x08。
    view.Set(7, true); // 绝对 bit10 置位后 buffer[1] 为 0x04。

    Assert.Equal(0x08, buffer[0]);
    Assert.Equal(0x04, buffer[1]);
    Assert.True(view.Get(0));
    Assert.False(view.Get(1));
    Assert.True(view.Get(7));
  }

  [Fact]
  public void Get_OutOfRange_Throws()
  {
    var view = new BitSpan(new byte[1].AsSpan());

    var exception = BitTestSupport.CaptureIndexException(view, 8);
    Assert.Equal("index", exception.ParamName);
    Assert.Equal<object>(8, exception.ActualValue);
  }

  #endregion

  #region SetAll / Not / And / Or / Xor（视图外位保持不变）

  [Fact]
  public void SetAll_True_SetsOnlyViewBits()
  {
    var buffer = new byte[2];
    var view = new BitSpan(buffer.AsSpan(), bitCount: 10, startBitOffset: 3);

    view.SetAll(true);

    // 绝对 bit3..12 置位：byte0 bits3-7、byte1 bits0-4。
    Assert.Equal(new byte[] { 0xF8, 0x1F }, buffer);
    for (var i = 0; i < view.Length; i++)
    {
      Assert.True(view.Get(i));
    }
  }

  [Fact]
  public void SetAll_False_ClearsOnlyViewBits()
  {
    var buffer = new byte[] { 0xFF, 0xFF };
    var view = new BitSpan(buffer.AsSpan(), bitCount: 10, startBitOffset: 3);

    view.SetAll(false);

    Assert.Equal(new byte[] { 0x07, 0xE0 }, buffer);
  }

  [Fact]
  public void Not_WholeView()
  {
    var buffer = new byte[] { 0xAA, 0x55 };

    new BitSpan(buffer.AsSpan()).Not();

    Assert.Equal(new byte[] { 0x55, 0xAA }, buffer);
  }

  [Fact]
  public void Not_OffsetView_LeavesOutsideBitsUntouched()
  {
    var buffer = new byte[] { 0xAA, 0x55, 0xAA };

    new BitSpan(buffer.AsSpan(), bitCount: 8, startBitOffset: 4).Not();

    // 仅翻转绝对 bit4..11：byte0 与 byte1 变为 0x5A，byte2 不变。
    Assert.Equal(new byte[] { 0x5A, 0x5A, 0xAA }, buffer);
  }

  [Fact]
  public void And_WholeView()
  {
    var lhs = new byte[] { 0x3C };
    var rhs = new byte[] { 0x0F };

    new BitSpan(lhs.AsSpan()).And(new BitSpan(rhs.AsSpan()));

    Assert.Equal(new byte[] { 0x0C }, lhs);
  }

  [Fact]
  public void Or_WholeView()
  {
    var lhs = new byte[] { 0x3C };
    var rhs = new byte[] { 0x0F };

    new BitSpan(lhs.AsSpan()).Or(new BitSpan(rhs.AsSpan()));

    Assert.Equal(new byte[] { 0x3F }, lhs);
  }

  [Fact]
  public void Xor_WholeView()
  {
    var lhs = new byte[] { 0x3C };
    var rhs = new byte[] { 0x0F };

    new BitSpan(lhs.AsSpan()).Xor(new BitSpan(rhs.AsSpan()));

    Assert.Equal(new byte[] { 0x33 }, lhs);
  }

  [Fact]
  public void Or_OffsetView_OnlyTouchesViewBits()
  {
    var lhs = new byte[] { 0x00 };
    var rhs = new byte[] { 0xFF };

    // 视图 = 绝对 bit4..7；或运算后只有高 4 位变化。
    new BitSpan(lhs.AsSpan(), bitCount: 4, startBitOffset: 4).Or(new BitSpan(rhs.AsSpan(), bitCount: 4, startBitOffset: 4));

    Assert.Equal(new byte[] { 0xF0 }, lhs);
  }

  [Fact]
  public void And_OffsetView_OnlyTouchesViewBits()
  {
    var lhs = new byte[] { 0xFF };
    var rhs = new byte[] { 0x00 };

    new BitSpan(lhs.AsSpan(), bitCount: 4, startBitOffset: 4).And(new BitSpan(rhs.AsSpan(), bitCount: 4, startBitOffset: 4));

    Assert.Equal(new byte[] { 0x0F }, lhs);
  }

  [Fact]
  public void Xor_OffsetView_OnlyTouchesViewBits()
  {
    var lhs = new byte[] { 0xFF };
    var rhs = new byte[] { 0xF0 };

    new BitSpan(lhs.AsSpan(), bitCount: 4, startBitOffset: 4).Xor(new BitSpan(rhs.AsSpan(), bitCount: 4, startBitOffset: 4));

    Assert.Equal(new byte[] { 0x0F }, lhs);
  }

  [Fact]
  public void And_LengthMismatch_Throws()
  {
    var lhs = new BitSpan(new byte[1].AsSpan());
    var rhs = new BitSpan(new byte[2].AsSpan());

    var exception = BitTestSupport.CaptureAndException(lhs, rhs);
    Assert.Equal("other", exception.ParamName);
  }

  #endregion

  #region Slice（零拷贝、共享缓冲区）

  [Fact]
  public void Slice_HasExpectedLengthAndBits()
  {
    var buffer = new byte[] { 0xCD, 0x01 };
    var view = new BitSpan(buffer.AsSpan());

    var slice = view.Slice(2, 6);

    Assert.Equal(6, slice.Length);
    Assert.Equal(2, slice.StartBitOffset);
    // 绝对 bit2..7 of 0xCD（1100 1101） = 1,1,0,0,1,1
    Assert.Equal(new bool[] { true, true, false, false, true, true }, slice.ToBoolArray());
  }

  [Fact]
  public void Slice_Chained_UsesAbsolutePositions()
  {
    var buffer = new byte[] { 0xCD, 0x01 };
    var view = new BitSpan(buffer.AsSpan());

    var slice = view.Slice(2, 10).Slice(2, 4);

    // 绝对 bit4..7 = 0,0,1,1（0xCD）。
    Assert.Equal(new bool[] { false, false, true, true }, slice.ToBoolArray());
  }

  [Fact]
  public void Slice_SharesBuffer_WriteThroughSliceVisibleInParent()
  {
    var buffer = new byte[2];
    var view = new BitSpan(buffer.AsSpan());
    var slice = view.Slice(8, 8);

    slice.Set(0, true); // 绝对 bit8 对应 buffer[1] 的 bit0。

    Assert.Equal(0x01, buffer[1]);
    Assert.True(view.Get(8));
  }

  [Fact]
  public void Slice_InvalidStart_ParamNameIsStart()
  {
    var view = new BitSpan(new byte[8].AsSpan());

    var exception = BitTestSupport.CaptureSliceException(view, 100, 1);
    Assert.Equal("start", exception.ParamName);
  }

  [Fact]
  public void Slice_InvalidLength_ParamNameAndActualValue()
  {
    var view = new BitSpan(new byte[8].AsSpan());

    var exception = BitTestSupport.CaptureSliceException(view, 60, 10);
    Assert.Equal("length", exception.ParamName);
    Assert.Equal<object>(10, exception.ActualValue);
  }

  [Fact]
  public void Slice_OverflowingArguments_ThrowsFromOwnValidation()
  {
    // start+length 溢出若绕过校验会落到 Span.Slice 的泛化异常，因此必须按参数名抛异常。
    var startException = BitTestSupport.CaptureSliceException(new BitSpan(new byte[8].AsSpan()), int.MaxValue - 5, 100);
    Assert.Equal("start", startException.ParamName);

    var lengthException = BitTestSupport.CaptureSliceException(new BitSpan(new byte[8].AsSpan()), 10, int.MaxValue);
    Assert.Equal("length", lengthException.ParamName);
    Assert.Equal<object>(int.MaxValue, lengthException.ActualValue);
  }

  [Fact]
  public void Slice_Empty_HasZeroLength()
  {
    var view = new BitSpan(new byte[2].AsSpan());

    var slice = view.Slice(5, 0);

    Assert.True(slice.IsEmpty);
    Assert.Empty(slice.ToBoolArray());
  }

  #endregion

  #region CopyBits / WriteBits（目标/视图其它位保持不变）

  [Fact]
  public void CopyBits_WholeView_DestinationPaddingPreserved()
  {
    var source = new byte[] { 0xCD, 0x01 };
    var view = new BitSpan(source.AsSpan());
    var destination = new byte[] { 0xAA, 0xAA };

    view.CopyBits(destination, bitOffset: 0, bitCount: 10);

    // dest[0] 全被覆盖 = 0xCD；dest[1] 仅低 2 位覆盖（bit0=1、bit1=0），其余保留 0xAA 的 0/1/0/1/0/1。
    Assert.Equal(new byte[] { 0xCD, 0xA9 }, destination);
  }

  [Fact]
  public void CopyBits_FromBitOffset_DestinationPaddingPreserved()
  {
    var source = new byte[] { 0xCD, 0x01 };
    var view = new BitSpan(source.AsSpan());
    var destination = new byte[] { 0xAA };

    // 源绝对 bit2..7 为 1,1,0,0,1,1，复制到 dest 低 6 位；dest bit6..7 保持 0xAA 的 0,1。
    view.CopyBits(destination, bitOffset: 2, bitCount: 6);

    Assert.Equal(new byte[] { 0xB3 }, destination);
  }

  [Fact]
  public void CopyBits_DestinationTooShort_Throws()
  {
    var view = new BitSpan(new byte[2].AsSpan());

    var exception = BitTestSupport.CaptureCopyBitsDestinationTooShort(
      view, new byte[1], bitOffset: 0, bitCount: 10);

    Assert.Equal("destination", exception.ParamName);
  }

  [Fact]
  public void CopyBits_SourceRangeInvalid_Throws()
  {
    var view = new BitSpan(new byte[1].AsSpan());

    var offsetException = BitTestSupport.CaptureCopyBitsRangeException(
      view, new byte[1], bitOffset: 9, bitCount: 1);
    Assert.Equal("bitOffset", offsetException.ParamName);

    var countException = BitTestSupport.CaptureCopyBitsRangeException(
      view, new byte[2], bitOffset: 4, bitCount: 5);
    Assert.Equal("bitCount", countException.ParamName);
  }

  [Fact]
  public void WriteBits_WholeView_EqualsSourceBytes()
  {
    var buffer = new byte[2];
    var view = new BitSpan(buffer.AsSpan());

    view.WriteBits(new byte[] { 0xCD, 0x01 }, bitOffset: 0, bitCount: 16);

    Assert.Equal(new byte[] { 0xCD, 0x01 }, buffer);
  }

  [Fact]
  public void WriteBits_WithOffset_LeavesViewOutsideBitsUntouched()
  {
    var buffer = new byte[2];
    var view = new BitSpan(buffer.AsSpan());

    // 把 source 的 bit0..7 写入视图 bit4..11：仅 0xCD 的 8 位落位。
    view.WriteBits(new byte[] { 0xCD }, bitOffset: 4, bitCount: 8);

    Assert.Equal(new byte[] { 0xD0, 0x0C }, buffer);
  }

  [Fact]
  public void WriteBits_SourceTooShort_Throws()
  {
    var view = new BitSpan(new byte[2].AsSpan());

    var exception = BitTestSupport.CaptureWriteBitsSourceTooShort(
      view, new byte[1], bitOffset: 0, bitCount: 10);

    Assert.Equal("source", exception.ParamName);
  }

  #endregion

  #region 数值读取（LSB0 / Msb0 绝对期望值；A-7 详见 BitOperationsFixTests）

  [Fact]
  public void GetByte_Lsb0_And_Msb0()
  {
    var view = new BitSpan(new byte[] { 0xCD }.AsSpan());

    Assert.Equal(0xCD, view.GetByte(0)); // 字段第 j 位对应结果第 j 位。
    Assert.Equal(0xB3, view.GetByte(0, order: BitOrder.Msb0)); // 字段第 j 位对应结果第 7-j 位（0xCD 位反转）。
  }

  [Fact]
  public void GetT_InvalidFieldLength_Throws()
  {
    var view = new BitSpan(new byte[2].AsSpan());

    Assert.Equal("length",
      BitTestSupport.CaptureGetTException<byte>(view, offset: 0, length: 0).ParamName);
    Assert.Equal("length",
      BitTestSupport.CaptureGetTException<byte>(view, offset: 0, length: 9).ParamName);
    Assert.Equal("length",
      BitTestSupport.CaptureGetTException<ushort>(view, offset: 0, length: 17).ParamName);
  }

  [Fact]
  public void GetT_OffsetOutOfRange_Throws()
  {
    var view = new BitSpan(new byte[1].AsSpan());

    var exception = BitTestSupport.CaptureGetTException<byte>(view, offset: 9, length: 8);

    Assert.Equal("offset", exception.ParamName);
    Assert.Equal<object>(9, exception.ActualValue);
  }

  [Fact]
  public void GetT_FieldExceedsView_Throws()
  {
    var view = new BitSpan(new byte[1].AsSpan(), bitCount: 8);

    var exception = BitTestSupport.CaptureGetTException<ushort>(view, offset: 4, length: 16);

    Assert.Equal("length", exception.ParamName);
  }

  [Fact]
  public void GetT_OversizedType_ThrowsNotSupported()
  {
    var view = new BitSpan(new byte[2].AsSpan());

    // decimal 占 16 字节，超过 Get<T> 的 8 字节上限，需用 CopyBits 读取。
    BitTestSupport.CaptureGetTNotSupported<decimal>(view, offset: 0, length: 16);
  }

  #endregion

  #region 转换 / 枚举（P2-2：位长精确）

  [Fact]
  public void ToBitArray_LengthExact_And_AbsoluteBits()
  {
    var buffer = new byte[] { 0xAB, 0x0D };
    var view = new BitSpan(buffer.AsSpan());

    var bits = view.ToBitArray();

    Assert.Equal(16, bits.Length);
    Assert.True(bits[0]);  // 0xAB bit0
    Assert.True(bits[7]);  // 0xAB bit7
    Assert.True(bits[8]);  // 0x0D bit0
    Assert.False(bits[9]); // 0x0D bit1
    Assert.False(bits[15]);
  }

  [Fact]
  public void ToBoolArray_LengthExact_And_AbsoluteBits()
  {
    var view = new BitSpan(new byte[] { 0xCD, 0x02 }.AsSpan(), bitCount: 10);

    var bits = view.ToBoolArray();

    Assert.Equal(10, bits.Length);
    Assert.Equal(new bool[] { true, false, true, true, false, false, true, true, false, true }, bits);
  }

  [Fact]
  public void FromBitArray_RoundTrips_Absolute()
  {
    var source = new System.Collections.BitArray(10);
    source[0] = true;
    source[3] = true;
    source[9] = true;

    var view = BitSpan.FromBitArray(source);

    Assert.Equal(10, view.Length);
    Assert.True(view.Get(0));
    Assert.False(view.Get(1));
    Assert.True(view.Get(3));
    Assert.True(view.Get(9));
    Assert.False(view.Get(4));

    var result = view.ToBitArray();
    Assert.Equal(10, result.Length);
    for (var i = 0; i < source.Length; i++)
    {
      Assert.Equal(source[i], result[i]);
    }
  }

  [Fact]
  public void FromBitArray_Null_Throws()
  {
    Assert.Throws<ArgumentNullException>(() => BitSpan.FromBitArray(null));
  }

  [Fact]
  public void Enumerator_YieldsBitsInIndexOrder()
  {
    var view = new BitSpan(new byte[] { 0xCD, 0x01 }.AsSpan());

    var bits = new System.Collections.Generic.List<bool>();
    foreach (var bit in view)
    {
      bits.Add(bit);
    }

    Assert.Equal(new bool[]
    {
      true, false, true, true, false, false, true, true,
      true, false, false, false, false, false, false, false
    }, bits);
  }

  #endregion
}

/// <summary>位视图测试共享的独立参考实现与 ref struct 异常捕获辅助（ref struct 不能被 lambda 捕获）。</summary>
internal static class BitTestSupport
{
  /// <summary>按 LSB0 参考实现读取绝对位。</summary>
  public static bool RefGet(byte[] buffer, int startBitOffset, int index)
  {
    var absolute = startBitOffset + index;
    return (buffer[absolute >> 3] & (1 << (absolute & 7))) != 0;
  }

  /// <summary>按 LSB0 参考实现写入绝对位。</summary>
  public static void RefSet(byte[] buffer, int startBitOffset, int index, bool value)
  {
    var absolute = startBitOffset + index;
    var mask = (byte)(1 << (absolute & 7));
    if (value)
    {
      buffer[absolute >> 3] |= mask;
    }
    else
    {
      buffer[absolute >> 3] &= (byte)~mask;
    }
  }

  /// <summary>获取绝对位的值（无视图偏移的原始字节位）。</summary>
  public static bool RawGet(byte[] buffer, int absoluteBit) =>
    (buffer[absoluteBit >> 3] & (1 << (absoluteBit & 7))) != 0;

  public static ArgumentOutOfRangeException CaptureIndexException(BitSpan span, int index)
  {
    try
    {
      span.Get(index);
    }
    catch (ArgumentOutOfRangeException exception)
    {
      return exception;
    }

    Assert.Fail($"Get({index}) 应抛 ArgumentOutOfRangeException。");
    return null!;
  }

  public static ArgumentOutOfRangeException CaptureIndexException(ReadOnlyBitSpan span, int index)
  {
    try
    {
      span.Get(index);
    }
    catch (ArgumentOutOfRangeException exception)
    {
      return exception;
    }

    Assert.Fail($"Get({index}) 应抛 ArgumentOutOfRangeException。");
    return null!;
  }

  public static ArgumentOutOfRangeException CaptureSliceException(BitSpan span, int start, int length)
  {
    try
    {
      span.Slice(start, length);
    }
    catch (ArgumentOutOfRangeException exception)
    {
      return exception;
    }

    Assert.Fail($"Slice({start}, {length}) 应抛 ArgumentOutOfRangeException。");
    return null!;
  }

  public static ArgumentOutOfRangeException CaptureSliceException(ReadOnlyBitSpan span, int start, int length)
  {
    try
    {
      span.Slice(start, length);
    }
    catch (ArgumentOutOfRangeException exception)
    {
      return exception;
    }

    Assert.Fail($"Slice({start}, {length}) 应抛 ArgumentOutOfRangeException。");
    return null!;
  }

  public static ArgumentException CaptureAndException(BitSpan lhs, BitSpan rhs)
  {
    try
    {
      lhs.And(rhs);
    }
    catch (ArgumentException exception)
    {
      return exception;
    }

    Assert.Fail("And(length mismatch) 应抛 ArgumentException。");
    return null!;
  }

  public static ArgumentException CaptureCopyBitsDestinationTooShort(
    BitSpan span, byte[] destination, int bitOffset, int bitCount)
  {
    try
    {
      span.CopyBits(destination, bitOffset, bitCount);
    }
    catch (ArgumentException exception)
    {
      return exception;
    }

    Assert.Fail("CopyBits(destination too short) 应抛 ArgumentException。");
    return null!;
  }

  public static ArgumentOutOfRangeException CaptureCopyBitsRangeException(
    BitSpan span, byte[] destination, int bitOffset, int bitCount)
  {
    try
    {
      span.CopyBits(destination, bitOffset, bitCount);
    }
    catch (ArgumentOutOfRangeException exception)
    {
      return exception;
    }

    Assert.Fail("CopyBits(无效源范围) 应抛 ArgumentOutOfRangeException。");
    return null!;
  }

  public static ArgumentException CaptureWriteBitsSourceTooShort(
    BitSpan span, byte[] source, int bitOffset, int bitCount)
  {
    try
    {
      span.WriteBits(source, bitOffset, bitCount);
    }
    catch (ArgumentException exception)
    {
      return exception;
    }

    Assert.Fail("WriteBits(source too short) 应抛 ArgumentException。");
    return null!;
  }

  public static ArgumentException CaptureBitMemoryAndException(BitMemory memory, BitSpan other)
  {
    try
    {
      memory.And(other);
    }
    catch (ArgumentException exception)
    {
      return exception;
    }

    Assert.Fail("BitMemory.And(length mismatch) 应抛 ArgumentException。");
    return null!;
  }

  public static ArgumentOutOfRangeException CaptureGetTException<T>(
    BitSpan span, int offset, int length) where T : unmanaged
  {
    try
    {
      span.GetT<T>(offset, length);
    }
    catch (ArgumentOutOfRangeException exception)
    {
      return exception;
    }

    Assert.Fail($"GetT<{typeof(T).Name}>({offset}, {length}) 应抛 ArgumentOutOfRangeException。");
    return null!;
  }

  public static void CaptureGetTNotSupported<T>(BitSpan span, int offset, int length) where T : unmanaged
  {
    try
    {
      span.GetT<T>(offset, length);
    }
    catch (NotSupportedException)
    {
      return;
    }

    Assert.Fail($"GetT<{typeof(T).Name}>() 应抛 NotSupportedException。");
  }

  public static ArgumentException CaptureCopyBitsDestinationTooShort(
    ReadOnlyBitSpan span, byte[] destination, int bitOffset, int bitCount)
  {
    try
    {
      span.CopyBits(destination, bitOffset, bitCount);
    }
    catch (ArgumentException exception)
    {
      return exception;
    }

    Assert.Fail("CopyBits(destination too short) 应抛 ArgumentException。");
    return null!;
  }

  public static ArgumentOutOfRangeException CaptureGetTException<T>(
    ReadOnlyBitSpan span, int offset, int length) where T : unmanaged
  {
    try
    {
      span.GetT<T>(offset, length);
    }
    catch (ArgumentOutOfRangeException exception)
    {
      return exception;
    }

    Assert.Fail($"GetT<{typeof(T).Name}>({offset}, {length}) 应抛 ArgumentOutOfRangeException。");
    return null!;
  }

  public static void CaptureGetTNotSupported<T>(ReadOnlyBitSpan span, int offset, int length)
    where T : unmanaged
  {
    try
    {
      span.GetT<T>(offset, length);
    }
    catch (NotSupportedException)
    {
      return;
    }

    Assert.Fail($"GetT<{typeof(T).Name}>() 应抛 NotSupportedException。");
  }
}
