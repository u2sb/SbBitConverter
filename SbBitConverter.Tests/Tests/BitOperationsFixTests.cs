using Sb.Extensions.System;
using Xunit;

namespace SbBitConverter.Tests.Tests;

/// <summary>验证 <see cref="BitOrder" /> 的位序映射：Lsb0 下字段第 j 位对应结果第 j 位，Msb0 下对应第 <c>length-1-j</c> 位。</summary>
/// <remarks>两种位序均右对齐、高位零扩展；检查值使用硬编码绝对期望值，不以两种位序互相自证。</remarks>
public sealed class BitOrderSemanticsFixTests
{
  [Fact]
  public void DefaultBitOrder_IsLsb0()
  {
    Assert.Equal(BitOrder.Lsb0, default(BitOrder));

    var view = new BitSpan(new byte[] { 0xCD }.AsSpan());
    Assert.Equal(view.GetByte(0), view.GetByte(0, order: BitOrder.Lsb0));
  }

  [Fact]
  public void GetByte_WholeByte_Lsb0AndMsb0_Absolute()
  {
    var view = new BitSpan(new byte[] { 0xCD }.AsSpan());

    // 0xCD = 1100 1101（LSB0）；位反转 = 1011 0011 = 0xB3。
    Assert.Equal(0xCD, view.GetByte(0));
    Assert.Equal(0xB3, view.GetByte(0, order: BitOrder.Msb0));
  }

  [Fact]
  public void GetByte_3BitField_Lsb0AndMsb0_Absolute()
  {
    var view = new BitSpan(new byte[] { 0x03 }.AsSpan());

    // 字段位（LSB0）为 1,1,0；Lsb0 得到 0b011=3，Msb0 得到 0b110=6（右对齐、高位零扩展）。
    Assert.Equal((byte)3, view.GetByte(0, length: 3));
    Assert.Equal((byte)6, view.GetByte(0, length: 3, order: BitOrder.Msb0));
  }

  [Fact]
  public void GetUInt16_12BitField_Lsb0AndMsb0_Absolute()
  {
    // 字段 bit0..11：0xAB 的 8 位 + 0x0D 的低 4 位（1,0,1,1）。
    var view = new BitSpan(new byte[] { 0xAB, 0x0D }.AsSpan(), bitCount: 12);

    // Lsb0 得到 0xDAB；Msb0 按 11-j 重排得到 0xD5B。
    Assert.Equal((ushort)0xDAB, view.GetUInt16(0, length: 12));
    Assert.Equal((ushort)0xD5B, view.GetUInt16(0, length: 12, order: BitOrder.Msb0));
  }

  [Fact]
  public void GetUInt16_FullWidth_Lsb0AndMsb0_Absolute()
  {
    var view = new BitSpan(new byte[] { 0xAB, 0xCD }.AsSpan());

    // Lsb0 得到 0xCDAB（低字节 0xAB、高字节 0xCD）；Msb0 按 16 位反转得到 0xD5B3。
    Assert.Equal((ushort)0xCDAB, view.GetUInt16(0));
    Assert.Equal((ushort)0xD5B3, view.GetUInt16(0, order: BitOrder.Msb0));
  }

  [Fact]
  public void GetUInt32_Lsb0AndMsb0_Absolute()
  {
    var view = new BitSpan(new byte[] { 0x00, 0x00, 0x00, 0x01 }.AsSpan());

    // 视图只有绝对 bit24 为 1。
    Assert.Equal(0x01000000u, view.GetUInt32(0));
    Assert.Equal(0x00000080u, view.GetUInt32(0, order: BitOrder.Msb0));
  }

  [Fact]
  public void GetUInt64_Lsb0AndMsb0_Absolute()
  {
    var view = new BitSpan(new byte[] { 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01 }.AsSpan());

    Assert.Equal(0x0100000000000000UL, view.GetUInt64(0));
    Assert.Equal(0x0000000000000080UL, view.GetUInt64(0, order: BitOrder.Msb0));
  }

  [Fact]
  public void GetT_LengthShorterThanType_ZeroExtendsHighBits()
  {
    var view = new BitSpan(new byte[] { 0x03 }.AsSpan());

    // 3 位结果最大 7，高位必须为 0（右侧对齐）。
    Assert.Equal((ushort)3, view.GetUInt16(0, length: 3));
    Assert.Equal((ushort)6, view.GetUInt16(0, length: 3, order: BitOrder.Msb0));
  }

  [Fact]
  public void ReadOnlyBitSpan_SameBitOrderSemantics()
  {
    var view = new ReadOnlyBitSpan(new byte[] { 0xCD, 0x01 }.AsSpan());

    Assert.Equal((ushort)0x01CD, view.GetUInt16(0));
    Assert.Equal((ushort)0xB380, view.GetUInt16(0, order: BitOrder.Msb0));
  }

  [Fact]
  public void BitMemory_SameBitOrderSemantics()
  {
    var view = new BitMemory(new byte[] { 0xCD, 0x01 }.AsMemory());

    Assert.Equal((ushort)0x01CD, view.GetUInt16(0));
    Assert.Equal((ushort)0xB380, view.GetUInt16(0, order: BitOrder.Msb0));
  }
}

/// <summary>
///   <c>ToBitArray</c> / <c>ToBoolArray</c> 的位长必须精确等于视图位长（而非整个缓冲区的位数）。
/// </summary>
public sealed class ToBitArrayLengthFixTests
{
  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  [InlineData(7)]
  [InlineData(8)]
  [InlineData(9)]
  [InlineData(16)]
  [InlineData(24)]
  public void ToBitArray_LengthEqualsViewLength(int bitCount)
  {
    var buffer = new byte[8];
    buffer[0] = 0xAB;
    buffer[1] = 0x0D;
    buffer[2] = 0xFF;

    var view = new BitSpan(buffer.AsSpan(), bitCount);
    var bits = view.ToBitArray();

    Assert.Equal(bitCount, bits.Length);
    for (var i = 0; i < bitCount; i++)
    {
      Assert.Equal(BitTestSupport.RawGet(buffer, i), bits[i]);
    }
  }

  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  [InlineData(7)]
  [InlineData(8)]
  [InlineData(9)]
  [InlineData(16)]
  [InlineData(24)]
  public void ToBoolArray_LengthEqualsViewLength(int bitCount)
  {
    var buffer = new byte[8];
    buffer[0] = 0xAB;
    buffer[1] = 0x0D;

    var view = new BitSpan(buffer.AsSpan(), bitCount);
    var bits = view.ToBoolArray();

    Assert.Equal(bitCount, bits.Length);
  }

  [Fact]
  public void ToBitArray_SmallerThanBuffer_NotWholeBuffer()
  {
    var buffer = new byte[3] { 0xAB, 0x0D, 0xFF };

    var bits = new BitSpan(buffer.AsSpan(), 16).ToBitArray();

    Assert.Equal(16, bits.Length);
    Assert.True(bits[0]);   // 0xAB bit0
    Assert.True(bits[8]);   // 0x0D bit0
    Assert.False(bits[15]); // 0x0D bit7 == 0
  }

  [Fact]
  public void ToBitArray_WithStartBitOffset_LengthExact()
  {
    var buffer = new byte[4] { 0xAB, 0x0D, 0xFF, 0x00 };
    var view = new BitSpan(buffer.AsSpan(), bitCount: 12, startBitOffset: 3);

    var bits = view.ToBitArray();

    Assert.Equal(12, bits.Length);
    for (var i = 0; i < 12; i++)
    {
      Assert.Equal(BitTestSupport.RawGet(buffer, 3 + i), bits[i]);
    }
  }

  [Fact]
  public void ToBitArray_BitMemoryAndReadOnlyBitSpan_LengthExact()
  {
    var buffer = new byte[8];
    buffer[0] = 0x01;

    var fromMemory = new BitMemory(buffer.AsMemory(), bitCount: 8);
    Assert.Equal(8, fromMemory.ToBitArray().Length);
    Assert.True(fromMemory.ToBitArray()[0]);

    var readOnly = new ReadOnlyBitSpan(buffer.AsSpan(), bitCount: 16);
    Assert.Equal(16, readOnly.ToBitArray().Length);
    Assert.True(readOnly.ToBitArray()[8] == false);

    var readOnlyWhole = new ReadOnlyBitSpan(buffer.AsSpan());
    Assert.Equal(64, readOnlyWhole.ToBitArray().Length);
  }
}

/// <summary>验证切片越界异常的参数名与实际值，以及超大缓冲区在构造期被拒绝而非溢出成负长度。</summary>
/// <remarks>巨型缓冲区测试分配 256 MiB，故归入禁止并行的并发与缓冲集合。</remarks>
[Collection(B1FixCollections.Name)]
public sealed class BitSpanBoundaryFixTests
{
  [Fact]
  public void Slice_InvalidArguments_ParamNameAndActualValueAreSet()
  {
    var startException = BitTestSupport.CaptureSliceException(new BitSpan(new byte[8].AsSpan()), 100, 1);
    Assert.Equal("start", startException.ParamName);

    var lengthException = BitTestSupport.CaptureSliceException(new BitSpan(new byte[8].AsSpan()), 60, 10);
    Assert.Equal("length", lengthException.ParamName);
    Assert.Equal<object>(10, lengthException.ActualValue);

    var readOnlyException = BitTestSupport.CaptureSliceException(new ReadOnlyBitSpan(new byte[8].AsSpan()), 100, 1);
    Assert.Equal("start", readOnlyException.ParamName);
  }

  [Fact]
  public void BitMemory_Slice_InvalidArguments_ParamNameAndActualValueAreSet()
  {
    var memory = new BitMemory(new byte[8].AsMemory());

    var startException = Assert.Throws<ArgumentOutOfRangeException>(() => memory.Slice(100, 1));
    Assert.Equal("start", startException.ParamName);

    var lengthException = Assert.Throws<ArgumentOutOfRangeException>(() => memory.Slice(60, 10));
    Assert.Equal("length", lengthException.ParamName);
    Assert.Equal<object>(10, lengthException.ActualValue);
  }

  [Fact]
  public void Constructor_TooLargeBuffer_RejectedInsteadOfNegativeLength()
  {
    var huge = new byte[(int.MaxValue / 8) + 1];

    AssertTooLargeBufferRejected(huge);
  }

  /// <summary>ref struct 局部变量不能进 lambda，故在普通方法体内构造。</summary>
  private static void AssertTooLargeBufferRejected(byte[] buffer)
  {
    try
    {
      var view = new BitSpan(buffer.AsSpan());
      Assert.Fail($"BitSpan(buffer) 不应构造成功：Length={view.Length}");
    }
    catch (ArgumentOutOfRangeException)
    {
    }

    try
    {
      var view = new BitSpan(buffer.AsSpan(), bitCount: 8);
      Assert.Fail($"BitSpan(buffer, 8) 不应构造成功：Length={view.Length}");
    }
    catch (ArgumentOutOfRangeException)
    {
    }

    try
    {
      var view = new ReadOnlyBitSpan(buffer.AsSpan());
      Assert.Fail($"ReadOnlyBitSpan(buffer) 不应构造成功：Length={view.Length}");
    }
    catch (ArgumentOutOfRangeException)
    {
    }

    try
    {
      var view = new BitMemory(buffer.AsMemory());
      Assert.Fail($"BitMemory(memory) 不应构造成功：Length={view.Length}");
    }
    catch (ArgumentOutOfRangeException)
    {
    }
  }
}

/// <summary>验证 <c>Span.ApplyEndianness</c> 的长度校验：<c>DCBA</c>/<c>ABCD</c>（恒等/整段翻转）接受奇数长度，<c>BADC</c>/<c>CDAB</c>（按 ushort 单元）对奇数长度抛异常。</summary>
[Collection(B1FixCollections.Name)]
public sealed class BestBitConverterEndiannessFixTests
{
  /// <summary>3 字节结构：修复前 DCBA 也会抛 <see cref="ArgumentException" />。</summary>
  private struct Odd3
  {
    public byte A;
    public byte B;
    public byte C;
  }

  [Fact]
  public void Dcba_OddSizeStruct_RoundTrips()
  {
    var value = new Odd3 { A = 0x11, B = 0x22, C = 0x33 };

    var bytes = value.ToByteArray(BigAndSmallEndianEncodingMode.DCBA);

    // DCBA：小端主机 = 恒等；大端主机 = 整段翻转。
    var expected = BitConverter.IsLittleEndian
      ? new byte[] { 0x11, 0x22, 0x33 }
      : new byte[] { 0x33, 0x22, 0x11 };
    Assert.Equal(expected, bytes);

    var roundTrip = bytes.ToT<Odd3>(BigAndSmallEndianEncodingMode.DCBA);
    Assert.Equal(value.A, roundTrip.A);
    Assert.Equal(value.B, roundTrip.B);
    Assert.Equal(value.C, roundTrip.C);
  }

  [Fact]
  public void TwoByteModes_OddLength_StillThrow()
  {
    var value = new Odd3 { A = 0x11, B = 0x22, C = 0x33 };

    Assert.Throws<ArgumentException>(() => value.ToByteArray(BigAndSmallEndianEncodingMode.BADC));
    Assert.Throws<ArgumentException>(() => value.ToByteArray(BigAndSmallEndianEncodingMode.CDAB));

    var data = new byte[] { 0x01, 0x02, 0x03 };
    Assert.Throws<ArgumentException>(() => data.AsSpan().ApplyEndianness(BigAndSmallEndianEncodingMode.BADC));
    Assert.Throws<ArgumentException>(() => data.AsSpan().ApplyEndianness(BigAndSmallEndianEncodingMode.CDAB));
  }

  [Fact]
  public void IdentityAndReverseModes_OddLength_DoNotThrow()
  {
    var data = new byte[] { 0x01, 0x02, 0x03 };

    data.AsSpan().ApplyEndianness(BigAndSmallEndianEncodingMode.DCBA);
    data.AsSpan().ApplyEndianness(BigAndSmallEndianEncodingMode.ABCD);

    // DCBA 与 ABCD 互为逆操作：连续施加后两种主机上都等价于一次整段翻转。
    Assert.Equal(new byte[] { 0x03, 0x02, 0x01 }, data);
  }
}
