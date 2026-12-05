using Sb.Extensions.System;
using Xunit;

namespace SbBitConverter.Tests.Tests;

/// <summary><see cref="BitMemory" />（可跨 <c>await</c> 保存的可写位视图，LSB0）的契约测试。</summary>
/// <remarks>期望值使用绝对值；与 <see cref="BitSpan" /> 共享同一 LSB0 语义，视图比特序不随 BitOrder 改变。</remarks>
public class BitMemoryTests
{
  #region 构造 / 属性

  [Fact]
  public void Constructor_FromMemory_LengthIsMemoryBits()
  {
    var buffer = new byte[4];

    var memory = new BitMemory(buffer.AsMemory());

    Assert.Equal(32, memory.Length);
    Assert.Equal(0, memory.StartBitOffset);
    Assert.Equal(4, memory.ByteLength);
    Assert.False(memory.IsEmpty);
  }

  [Fact]
  public void Constructor_FromByteArray_ImplicitMemoryConversion()
  {
    var buffer = new byte[] { 0xAA, 0xBB };

    var memory = new BitMemory(buffer);

    Assert.Equal(16, memory.Length);
    Assert.Equal(buffer, memory.Memory.ToArray());
  }

  [Fact]
  public void Constructor_WithBitCountAndOffset_Properties()
  {
    var buffer = new byte[4];

    var memory = new BitMemory(buffer.AsMemory(), bitCount: 20, startBitOffset: 4);

    Assert.Equal(20, memory.Length);
    Assert.Equal(4, memory.StartBitOffset);
    Assert.Equal(3, memory.ByteLength); // (4 + 20 + 7) >> 3
    Assert.Equal(3, memory.Memory.Length);
  }

  [Fact]
  public void Constructor_ZeroBitCount_IsEmpty()
  {
    var memory = new BitMemory(new byte[1].AsMemory(), bitCount: 0);

    Assert.Equal(0, memory.Length);
    Assert.True(memory.IsEmpty);
  }

  [Fact]
  public void Constructor_NegativeBitCount_Throws() =>
    Assert.Throws<ArgumentOutOfRangeException>(() => new BitMemory(new byte[1].AsMemory(), bitCount: -1));

  [Theory]
  [InlineData(8)]
  [InlineData(-1)]
  public void Constructor_StartBitOffsetOutOfRange_Throws(int startBitOffset) =>
    Assert.Throws<ArgumentOutOfRangeException>(
      () => new BitMemory(new byte[4].AsMemory(), bitCount: 8, startBitOffset: startBitOffset));

  [Fact]
  public void Constructor_InsufficientBuffer_Throws() =>
    Assert.Throws<ArgumentException>(() => new BitMemory(new byte[1].AsMemory(), bitCount: 9));

  #endregion

  #region Get / Set / indexer / SetAll

  [Fact]
  public void Set_And_Get_AbsoluteBits()
  {
    var buffer = new byte[1];
    var memory = new BitMemory(buffer.AsMemory());

    memory[0] = true;
    memory[7] = true;

    Assert.True(memory[0]);
    Assert.False(memory[1]);
    Assert.True(memory[7]);
    Assert.Equal(0x81, buffer[0]);
  }

  [Fact]
  public void OffsetView_GetSet_UseAbsoluteBitPositions()
  {
    var buffer = new byte[2];
    var memory = new BitMemory(buffer.AsMemory(), bitCount: 10, startBitOffset: 3);

    memory.Set(0, true); // 绝对 bit3
    memory.Set(7, true); // 绝对 bit10

    Assert.Equal(new byte[] { 0x08, 0x04 }, buffer);
    Assert.True(memory.Get(0));
    Assert.False(memory.Get(1));
    Assert.True(memory.Get(7));
  }

  [Fact]
  public void Get_OutOfRange_Throws()
  {
    var memory = new BitMemory(new byte[1].AsMemory());

    var exception = Assert.Throws<ArgumentOutOfRangeException>(() => memory.Get(8));

    Assert.Equal("index", exception.ParamName);
    Assert.Equal<object>(8, exception.ActualValue);
  }

  [Fact]
  public void SetAll_True_SetsOnlyViewBits()
  {
    var buffer = new byte[2];
    var memory = new BitMemory(buffer.AsMemory(), bitCount: 10, startBitOffset: 3);

    memory.SetAll(true);

    Assert.Equal(new byte[] { 0xF8, 0x1F }, buffer);
  }

  [Fact]
  public void SetAll_False_ClearsOnlyViewBits()
  {
    var buffer = new byte[] { 0xFF, 0xFF };
    var memory = new BitMemory(buffer.AsMemory(), bitCount: 10, startBitOffset: 3);

    memory.SetAll(false);

    Assert.Equal(new byte[] { 0x07, 0xE0 }, buffer);
  }

  #endregion

  #region 位运算

  [Fact]
  public void Not_WholeView()
  {
    var buffer = new byte[] { 0xAA, 0x55 };
    var memory = new BitMemory(buffer.AsMemory());

    memory.Not();

    Assert.Equal(new byte[] { 0x55, 0xAA }, buffer);
  }

  [Fact]
  public void And_WholeView()
  {
    var lhs = new byte[] { 0x3C };
    var rhs = new byte[] { 0x0F };
    var memory = new BitMemory(lhs.AsMemory());

    memory.And(new BitSpan(rhs.AsSpan()));

    Assert.Equal(new byte[] { 0x0C }, lhs);
  }

  [Fact]
  public void Or_WholeView()
  {
    var lhs = new byte[] { 0x3C };
    var rhs = new byte[] { 0x0F };
    var memory = new BitMemory(lhs.AsMemory());

    memory.Or(new BitSpan(rhs.AsSpan()));

    Assert.Equal(new byte[] { 0x3F }, lhs);
  }

  [Fact]
  public void Xor_WholeView()
  {
    var lhs = new byte[] { 0x3C };
    var rhs = new byte[] { 0x0F };
    var memory = new BitMemory(lhs.AsMemory());

    memory.Xor(new BitSpan(rhs.AsSpan()));

    Assert.Equal(new byte[] { 0x33 }, lhs);
  }

  [Fact]
  public void Or_OffsetView_OnlyTouchesViewBits()
  {
    var lhs = new byte[] { 0x00 };
    var rhs = new byte[] { 0xFF };
    var memory = new BitMemory(lhs.AsMemory(), bitCount: 4, startBitOffset: 4);

    memory.Or(new BitSpan(rhs.AsSpan(), bitCount: 4, startBitOffset: 4));

    Assert.Equal(new byte[] { 0xF0 }, lhs);
  }

  [Fact]
  public void And_LengthMismatch_Throws()
  {
    var memory = new BitMemory(new byte[1].AsMemory());
    var other = new BitSpan(new byte[2].AsSpan());

    var exception = BitTestSupport.CaptureBitMemoryAndException(memory, other);

    Assert.Equal("other", exception.ParamName);
  }

  #endregion

  #region Slice / CopyBits / WriteBits

  [Fact]
  public void Slice_HasExpectedBits_AndSharesMemory()
  {
    var buffer = new byte[] { 0xCD, 0x01 };
    var memory = new BitMemory(buffer.AsMemory());

    var slice = memory.Slice(2, 6);

    Assert.Equal(6, slice.Length);
    Assert.Equal(new bool[] { true, true, false, false, true, true }, slice.ToBoolArray());

    slice.Set(0, false); // 绝对 bit2 对应 0xCD 的 bit2 清零
    Assert.Equal(0xC9, buffer[0]);
    Assert.False(memory.Get(2));
  }

  [Fact]
  public void Slice_Invalid_Throws()
  {
    var memory = new BitMemory(new byte[8].AsMemory());

    Assert.Throws<ArgumentOutOfRangeException>(() => memory.Slice(70, 1));
  }

  [Fact]
  public void CopyBits_DestinationPaddingPreserved()
  {
    var source = new byte[] { 0xCD, 0x01 };
    var memory = new BitMemory(source.AsMemory());
    var destination = new byte[] { 0xAA, 0xAA };

    memory.CopyBits(destination, bitOffset: 0, bitCount: 10);

    // dest[0] 全被覆盖 = 0xCD；dest[1] 仅低 2 位覆盖（bit0=1、bit1=0），其余保留 0xAA。
    Assert.Equal(new byte[] { 0xCD, 0xA9 }, destination);
  }

  [Fact]
  public void CopyBits_DestinationTooShort_Throws()
  {
    var memory = new BitMemory(new byte[2].AsMemory());

    var exception = Assert.Throws<ArgumentException>(
      () => memory.CopyBits(new byte[1], bitOffset: 0, bitCount: 10));

    Assert.Equal("destination", exception.ParamName);
  }

  [Fact]
  public void WriteBits_WithOffset_LeavesViewOutsideBitsUntouched()
  {
    var buffer = new byte[2];
    var memory = new BitMemory(buffer.AsMemory());

    memory.WriteBits(new byte[] { 0xCD }, bitOffset: 4, bitCount: 8);

    Assert.Equal(new byte[] { 0xD0, 0x0C }, buffer);
  }

  [Fact]
  public void WriteBits_SourceTooShort_Throws()
  {
    var memory = new BitMemory(new byte[2].AsMemory());

    var exception = Assert.Throws<ArgumentException>(
      () => memory.WriteBits(new byte[1], bitOffset: 0, bitCount: 10));

    Assert.Equal("source", exception.ParamName);
  }

  #endregion

  #region 数值读取

  [Fact]
  public void GetUInt16_Lsb0_And_Msb0_Absolute()
  {
    var memory = new BitMemory(new byte[] { 0xCD, 0x01 }.AsMemory());

    Assert.Equal((ushort)0x01CD, memory.GetUInt16(0, length: 16));
    Assert.Equal((ushort)0x01CD, memory.GetUInt16(0, length: 16, order: BitOrder.Lsb0));
    Assert.Equal((ushort)0xB380, memory.GetUInt16(0, length: 16, order: BitOrder.Msb0));
  }

  [Fact]
  public void GetByte_Absolute()
  {
    var memory = new BitMemory(new byte[] { 0xCD }.AsMemory());

    Assert.Equal(0xCD, memory.GetByte(0));
    Assert.Equal(0xB3, memory.GetByte(0, order: BitOrder.Msb0));
  }

  #endregion

  #region ToBitArray / ToBoolArray（P2-2：位长精确）

  [Fact]
  public void ToBitArray_LengthExact_And_AbsoluteBits()
  {
    var memory = new BitMemory(new byte[] { 0x01, 0x00 }.AsMemory(), bitCount: 8);

    var bits = memory.ToBitArray();

    Assert.Equal(8, bits.Length);
    Assert.True(bits[0]);
    Assert.False(bits[1]);
  }

  [Fact]
  public void ToBoolArray_LengthExact_And_AbsoluteBits()
  {
    var memory = new BitMemory(new byte[] { 0xCD, 0x02 }.AsMemory(), bitCount: 10);

    var bits = memory.ToBoolArray();

    Assert.Equal(10, bits.Length);
    Assert.Equal(new bool[] { true, false, true, true, false, false, true, true, false, true }, bits);
  }

  #endregion

  #region Equals / EqualsStorage / GetHashCode

  [Fact]
  public void Equals_SameStorage_ContentAndStorageEqual()
  {
    var buffer = new byte[4];
    var a = new BitMemory(buffer.AsMemory(), bitCount: 32);
    var b = new BitMemory(buffer.AsMemory(), bitCount: 32);

    Assert.True(a.Equals(b));
    Assert.True(a.EqualsStorage(b));
    Assert.True(a == b);
    Assert.False(a != b);
    Assert.Equal(a.GetHashCode(), b.GetHashCode());
  }

  [Fact]
  public void Equals_DifferentStorageSameContent_ContentEqualStorageDifferent()
  {
    var a = new BitMemory(new byte[] { 0xCD, 0x01 }.AsMemory());
    var b = new BitMemory(new byte[] { 0xCD, 0x01 }.AsMemory());

    Assert.True(a.Equals(b));          // 内容比较：逐位相同
    Assert.False(a.EqualsStorage(b));  // 存储比较：不同底层数组
    Assert.True(a == b);
    Assert.Equal(a.GetHashCode(), b.GetHashCode());
  }

  [Fact]
  public void Equals_DifferentContent_False()
  {
    var a = new BitMemory(new byte[] { 0x00 }.AsMemory());
    var b = new BitMemory(new byte[] { 0x01 }.AsMemory());

    Assert.False(a.Equals(b));
    Assert.True(a != b);
  }

  [Fact]
  public void Equals_DifferentLength_False()
  {
    var a = new BitMemory(new byte[2].AsMemory(), bitCount: 16);
    var b = new BitMemory(new byte[3].AsMemory(), bitCount: 24);

    Assert.False(a.Equals(b));
    Assert.False(a == b);
  }

  #endregion

  #region 零拷贝属性 / Pin

  [Fact]
  public void BitSpanProperty_ZeroCopy()
  {
    var buffer = new byte[1];
    var memory = new BitMemory(buffer.AsMemory());

    memory.BitSpan.Set(0, true);

    Assert.Equal(0x01, buffer[0]);
    Assert.True(memory.Get(0));
  }

  [Fact]
  public void MemoryProperty_ExposesSameStorage()
  {
    var buffer = new byte[1];
    var memory = new BitMemory(buffer.AsMemory());

    memory.Memory.Span[0] = 0xFF;

    Assert.Equal(0xFF, buffer[0]);
  }

  [Fact]
  public unsafe void Pin_ReturnsPinnedHandle()
  {
    var memory = new BitMemory(new byte[4].AsMemory());

    using var handle = memory.Pin();

    Assert.True(handle.Pointer != null);
  }

  #endregion
}
