using Sb.Extensions.System;
using Xunit;

namespace SbBitConverter.Tests.Tests;

/// <summary>验证 <see cref="ReadOnlyBitSpan" />（只读位视图，LSB0）的契约：与 <see cref="BitSpan" /> 结果逐位一致。</summary>
/// <remarks><see cref="BitSpan" /> 到 <see cref="ReadOnlyBitSpan" /> 的隐式转换零拷贝；只读视图不提供 Set。</remarks>
public class ReadOnlyBitSpanTests
{
  #region 构造 / 属性

  [Fact]
  public void Constructor_FromReadOnlySpan_LengthIsBufferBits()
  {
    var buffer = new byte[] { 0xCD, 0x01 };

    var view = new ReadOnlyBitSpan(buffer.AsSpan());

    Assert.Equal(16, view.Length);
    Assert.Equal(0, view.StartBitOffset);
    Assert.Equal(2, view.ByteLength);
    Assert.False(view.IsEmpty);
    Assert.Equal(2, view.Span.Length);
  }

  [Fact]
  public void Constructor_WithBitCountAndOffset_Properties()
  {
    var buffer = new byte[4];

    var view = new ReadOnlyBitSpan(buffer.AsSpan(), bitCount: 10, startBitOffset: 5);

    Assert.Equal(10, view.Length);
    Assert.Equal(5, view.StartBitOffset);
    Assert.Equal(2, view.ByteLength);
  }

  [Fact]
  public void Constructor_NegativeBitCount_Throws()
  {
    var exception = Assert.Throws<ArgumentOutOfRangeException>(
      () => new ReadOnlyBitSpan(new byte[1].AsSpan(), bitCount: -1));

    Assert.Equal("bitCount", exception.ParamName);
  }

  [Theory]
  [InlineData(8)]
  [InlineData(-1)]
  public void Constructor_StartBitOffsetOutOfRange_Throws(int startBitOffset)
  {
    var exception = Assert.Throws<ArgumentOutOfRangeException>(
      () => new ReadOnlyBitSpan(new byte[4].AsSpan(), bitCount: 8, startBitOffset: startBitOffset));

    Assert.Equal("startBitOffset", exception.ParamName);
  }

  [Fact]
  public void Constructor_InsufficientBuffer_Throws()
  {
    var exception = Assert.Throws<ArgumentException>(
      () => new ReadOnlyBitSpan(new byte[1].AsSpan(), bitCount: 9));

    Assert.Equal("buffer", exception.ParamName);
  }

  #endregion

  #region Get / indexer（LSB0 绝对期望值）

  [Fact]
  public void Get_And_Indexer_AbsoluteBits()
  {
    var buffer = new byte[] { 0xCD, 0x01 };
    var view = new ReadOnlyBitSpan(buffer.AsSpan());

    Assert.True(view[0]);
    Assert.False(view[1]);
    Assert.True(view[2]);
    Assert.True(view[3]);
    Assert.True(view[8]);
    Assert.False(view[9]);
    Assert.False(view[15]);
  }

  [Fact]
  public void OffsetView_Get_UsesAbsoluteBitPositions()
  {
    var buffer = new byte[] { 0xCD, 0x01 };
    var view = new ReadOnlyBitSpan(buffer.AsSpan(), bitCount: 8, startBitOffset: 4);

    // 视图 bit0 = 绝对 bit4 of 0xCD = 0；bit3 = 绝对 bit7 = 1。
    Assert.False(view.Get(0));
    Assert.True(view.Get(3));
  }

  [Fact]
  public void Get_OutOfRange_Throws()
  {
    var view = new ReadOnlyBitSpan(new byte[1].AsSpan());

    var exception = BitTestSupport.CaptureIndexException(view, 8);
    Assert.Equal("index", exception.ParamName);
    Assert.Equal<object>(8, exception.ActualValue);
  }

  #endregion

  #region BitSpan → ReadOnlyBitSpan 隐式转换（零拷贝）

  [Fact]
  public void ImplicitConversion_FromBitSpan_SameLengthOffsetAndBits()
  {
    var buffer = new byte[] { 0xCD, 0x01 };
    var writable = new BitSpan(buffer.AsSpan(), bitCount: 10, startBitOffset: 3);

    ReadOnlyBitSpan readOnly = writable;

    Assert.Equal(writable.Length, readOnly.Length);
    Assert.Equal(writable.StartBitOffset, readOnly.StartBitOffset);
    Assert.Equal(writable.ToBoolArray(), readOnly.ToBoolArray());
  }

  [Fact]
  public void ImplicitConversion_FromBitSpan_ReflectsLaterWrites()
  {
    var buffer = new byte[] { 0x00, 0x00 };
    var writable = new BitSpan(buffer.AsSpan());
    ReadOnlyBitSpan readOnly = writable;

    writable.Set(0, true);
    writable.Set(9, true);

    Assert.True(readOnly.Get(0));
    Assert.False(readOnly.Get(1));
    Assert.True(readOnly.Get(9));
  }

  [Fact]
  public void ReadOnlySpanAndBitSpan_ProduceIdenticalBits()
  {
    var buffer = new byte[] { 0xCD, 0x01 };

    var writable = new BitSpan(buffer.AsSpan());
    var readOnly = new ReadOnlyBitSpan(buffer.AsSpan());

    Assert.Equal(writable.Length, readOnly.Length);
    for (var i = 0; i < readOnly.Length; i++)
    {
      Assert.Equal(writable.Get(i), readOnly.Get(i));
    }
  }

  #endregion

  #region Slice / CopyBits

  [Fact]
  public void Slice_HasExpectedBits()
  {
    var buffer = new byte[] { 0xCD, 0x01 };
    var view = new ReadOnlyBitSpan(buffer.AsSpan());

    var slice = view.Slice(2, 6);

    Assert.Equal(6, slice.Length);
    Assert.Equal(new bool[] { true, true, false, false, true, true }, slice.ToBoolArray());
  }

  [Fact]
  public void Slice_InvalidStart_ParamNameIsStart()
  {
    var view = new ReadOnlyBitSpan(new byte[8].AsSpan());

    Assert.Equal("start", BitTestSupport.CaptureSliceException(view, 100, 1).ParamName);
  }

  [Fact]
  public void Slice_InvalidLength_ParamNameIsLength()
  {
    var view = new ReadOnlyBitSpan(new byte[8].AsSpan());

    var exception = BitTestSupport.CaptureSliceException(view, 60, 10);

    Assert.Equal("length", exception.ParamName);
    Assert.Equal<object>(10, exception.ActualValue);
  }

  [Fact]
  public void CopyBits_DestinationPaddingPreserved()
  {
    var view = new ReadOnlyBitSpan(new byte[] { 0xCD, 0x01 }.AsSpan());
    var destination = new byte[] { 0xAA, 0xAA };

    view.CopyBits(destination, bitOffset: 0, bitCount: 10);

    Assert.Equal(new byte[] { 0xCD, 0xA9 }, destination);
  }

  [Fact]
  public void CopyBits_DestinationTooShort_Throws()
  {
    var view = new ReadOnlyBitSpan(new byte[2].AsSpan());

    var exception = BitTestSupport.CaptureCopyBitsDestinationTooShort(
      view, new byte[1], bitOffset: 0, bitCount: 10);

    Assert.Equal("destination", exception.ParamName);
  }

  #endregion

  #region 数值读取 / 转换 / 枚举

  [Fact]
  public void GetByte_Lsb0_And_Msb0_Absolute()
  {
    var view = new ReadOnlyBitSpan(new byte[] { 0xCD }.AsSpan());

    Assert.Equal(0xCD, view.GetByte(0));
    Assert.Equal(0xB3, view.GetByte(0, order: BitOrder.Msb0));
  }

  [Fact]
  public void GetT_InvalidParameters_Throw()
  {
    var view = new ReadOnlyBitSpan(new byte[2].AsSpan());
    var shortView = new ReadOnlyBitSpan(new byte[2].AsSpan(), bitCount: 8);

    Assert.Equal("length",
      BitTestSupport.CaptureGetTException<byte>(view, offset: 0, length: 0).ParamName);
    Assert.Equal("offset",
      BitTestSupport.CaptureGetTException<byte>(shortView, offset: 9, length: 8).ParamName);
    BitTestSupport.CaptureGetTNotSupported<decimal>(view, offset: 0, length: 16);
  }

  [Fact]
  public void ToBitArray_LengthExact_And_AbsoluteBits()
  {
    var view = new ReadOnlyBitSpan(new byte[] { 0xAB, 0x0D }.AsSpan());

    var bits = view.ToBitArray();

    Assert.Equal(16, bits.Length);
    Assert.True(bits[0]);
    Assert.True(bits[8]);
    Assert.False(bits[9]);
  }

  [Fact]
  public void ToBoolArray_LengthExact()
  {
    var view = new ReadOnlyBitSpan(new byte[] { 0xCD, 0x02 }.AsSpan(), bitCount: 10);

    var bits = view.ToBoolArray();

    Assert.Equal(10, bits.Length);
    Assert.Equal(new bool[] { true, false, true, true, false, false, true, true, false, true }, bits);
  }

  [Fact]
  public void Enumerator_YieldsBitsInIndexOrder()
  {
    var view = new ReadOnlyBitSpan(new byte[] { 0xCD, 0x01 }.AsSpan());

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

  [Fact]
  public void EmptyView_PropertiesAndEmptyArray()
  {
    var view = new ReadOnlyBitSpan(ReadOnlySpan<byte>.Empty);

    Assert.True(view.IsEmpty);
    Assert.Equal(0, view.Length);
    Assert.Empty(view.ToBoolArray());
    Assert.Empty(view.ToBitArray());
  }

  #endregion
}
