// 补充覆盖：批量转端 Bulk API（W1）
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using Sb.Extensions.System;
using Converter = Sb.Extensions.System.SbBitConverter;

namespace SbBitConverter.Tests.Tests;

public class SbBitConverterBulkTests
{
  private static readonly BigAndSmallEndianEncodingMode[] AllModes =
  [
    BigAndSmallEndianEncodingMode.DCBA,
    BigAndSmallEndianEncodingMode.ABCD,
    BigAndSmallEndianEncodingMode.BADC,
    BigAndSmallEndianEncodingMode.CDAB
  ];

  #region 读/写往返

  [Theory]
  [MemberData(nameof(AllModesMember))]
  public void ReadWriteBulk_RoundTrip_Int32(BigAndSmallEndianEncodingMode mode)
  {
    int[] values = [1, -2, 3, -4, int.MaxValue, int.MinValue, 0x12345678];
    var bytes = new byte[values.Length * sizeof(int)];

    Converter.WriteBulk(values.AsSpan(), bytes, sizeof(int), mode);

    var result = new int[values.Length];
    Converter.ReadBulk(bytes, result, sizeof(int), mode);

    Assert.Equal(values, result);
  }

  [Theory]
  [MemberData(nameof(AllModesMember))]
  public void ReadWriteBulk_RoundTrip_Int64(BigAndSmallEndianEncodingMode mode)
  {
    long[] values = [1L, -2L, long.MaxValue, long.MinValue, 0x0123456789ABCDEF];
    var bytes = new byte[values.Length * sizeof(long)];

    Converter.WriteBulk(values.AsSpan(), bytes, sizeof(long), mode);

    var result = new long[values.Length];
    Converter.ReadBulk(bytes, result, sizeof(long), mode);

    Assert.Equal(values, result);
  }

  [Theory]
  [MemberData(nameof(AllModesMember))]
  public void ReadWriteBulk_RoundTrip_UInt16(BigAndSmallEndianEncodingMode mode)
  {
    ushort[] values = [0x0000, 0xFFFF, 0x1234, 0xABCD, 1];
    var bytes = new byte[values.Length * sizeof(ushort)];

    Converter.WriteBulk(values.AsSpan(), bytes, sizeof(ushort), mode);

    var result = new ushort[values.Length];
    Converter.ReadBulk(bytes, result, sizeof(ushort), mode);

    Assert.Equal(values, result);
  }

  public static TheoryData<BigAndSmallEndianEncodingMode> AllModesMember() =>
    new() { BigAndSmallEndianEncodingMode.DCBA, BigAndSmallEndianEncodingMode.ABCD, BigAndSmallEndianEncodingMode.BADC, BigAndSmallEndianEncodingMode.CDAB };

  #endregion

  #region 与逐元素 ApplyEndianness 结果一致

  [Theory]
  [InlineData(2)]
  [InlineData(4)]
  [InlineData(8)]
  public void WriteBulk_MatchesPerElementApplyEndianness(int elementSize)
  {
    var random = new Random(42);
    var elementCount = 5;
    var values = new byte[elementCount * elementSize];
    random.NextBytes(values);

    var bulkDest = new byte[values.Length];
    Converter.WriteBulk(values, bulkDest, elementSize, BigAndSmallEndianEncodingMode.ABCD);

    // 逐元素：先拷贝，再对每个元素 ApplyEndianness
    var perElementDest = new byte[values.Length];
    values.CopyTo(perElementDest, 0);
    for (var offset = 0; offset < perElementDest.Length; offset += elementSize)
    {
      perElementDest.AsSpan(offset, elementSize).ApplyEndianness(BigAndSmallEndianEncodingMode.ABCD);
    }

    Assert.Equal(perElementDest, bulkDest);
  }

  [Theory]
  [InlineData(2)]
  [InlineData(4)]
  [InlineData(8)]
  public void ReadBulk_MatchesPerElementApplyEndianness(int elementSize)
  {
    var random = new Random(1234);
    var elementCount = 5;
    var source = new byte[elementCount * elementSize];
    random.NextBytes(source);

    var bulkDest = new byte[source.Length];
    Converter.ReadBulk(source, bulkDest, elementSize, BigAndSmallEndianEncodingMode.CDAB);

    var perElementDest = new byte[source.Length];
    source.CopyTo(perElementDest, 0);
    for (var offset = 0; offset < perElementDest.Length; offset += elementSize)
    {
      perElementDest.AsSpan(offset, elementSize).ApplyEndianness(BigAndSmallEndianEncodingMode.CDAB);
    }

    Assert.Equal(perElementDest, bulkDest);
  }

  [Theory]
  [MemberData(nameof(AllModesMember))]
  public void ApplyEndiannessPerElement_MatchesPerElementApplyEndianness(BigAndSmallEndianEncodingMode mode)
  {
    var random = new Random(7);
    var buffer = new byte[3 * 8];
    random.NextBytes(buffer);

    var expected = new byte[buffer.Length];
    buffer.CopyTo(expected, 0);
    for (var offset = 0; offset < expected.Length; offset += 8)
    {
      expected.AsSpan(offset, 8).ApplyEndianness(mode);
    }

    Converter.ApplyEndiannessPerElement(buffer, 8, mode);

    Assert.Equal(expected, buffer);
  }

  #endregion

  #region 与 ToT/WriteTo 逐元素结果等价

  [Theory]
  [MemberData(nameof(AllModesMember))]
  public void WriteBulk_EquivalentToPerElementWriteTo(BigAndSmallEndianEncodingMode mode)
  {
    int[] values = [0x11223344, unchecked((int)0xAABBCCDD), 42];

    var bulkDest = new byte[values.Length * sizeof(int)];
    Converter.WriteBulk(values.AsSpan(), bulkDest, sizeof(int), mode);

    var perElementDest = new byte[values.Length * sizeof(int)];
    for (var i = 0; i < values.Length; i++)
    {
      values[i].WriteTo(perElementDest.AsSpan(i * sizeof(int), sizeof(int)), mode);
    }

    Assert.Equal(perElementDest, bulkDest);
  }

  [Theory]
  [MemberData(nameof(AllModesMember))]
  public void ReadBulk_EquivalentToPerElementToT(BigAndSmallEndianEncodingMode mode)
  {
    // 以 WriteTo 逐元素构造的负载
    int[] values = [0x11223344, unchecked((int)0xAABBCCDD), 42];
    var source = new byte[values.Length * sizeof(int)];
    for (var i = 0; i < values.Length; i++)
    {
      values[i].WriteTo(source.AsSpan(i * sizeof(int), sizeof(int)), mode);
    }

    var bulkResult = new int[values.Length];
    Converter.ReadBulk(source, bulkResult, sizeof(int), mode);

    for (var i = 0; i < values.Length; i++)
    {
      var perElement = source.AsSpan(i * sizeof(int), sizeof(int)).ToT<int>(mode);
      Assert.Equal(perElement, bulkResult[i]);
    }
  }

  #endregion

  #region 异常与边界

  [Fact]
  public void WriteBulk_SourceTooShort_ThrowsInvalidArrayLength()
  {
    var destination = new byte[8];
    Assert.Throws<InvalidArrayLengthException>(() =>
      Converter.WriteBulk(new int[] { 1, 2, 3 }, destination, sizeof(int),
        BigAndSmallEndianEncodingMode.ABCD));
  }

  [Fact]
  public void ReadBulk_SourceTooShort_ThrowsInvalidArrayLength()
  {
    var result = new int[4];
    Assert.Throws<InvalidArrayLengthException>(() =>
      Converter.ReadBulk(new byte[4], result, sizeof(int), BigAndSmallEndianEncodingMode.ABCD));
  }

  [Theory]
  [MemberData(nameof(AllModesMember))]
  public void ApplyEndiannessPerElement_OddElementSize_ThrowsEvenForDcba(BigAndSmallEndianEncodingMode mode)
  {
    var buffer = new byte[9];
    Assert.Throws<ArgumentException>(() => Converter.ApplyEndiannessPerElement(buffer, 3, mode));
  }

  [Theory]
  [MemberData(nameof(AllModesMember))]
  public void ReadBulk_OddElementSize_Throws(BigAndSmallEndianEncodingMode mode)
  {
    var result = new byte[6];
    Assert.Throws<ArgumentException>(() =>
      Converter.ReadBulk(new byte[6], result, 3, mode));
  }

  [Theory]
  [MemberData(nameof(AllModesMember))]
  public void WriteBulk_OddElementSize_Throws(BigAndSmallEndianEncodingMode mode)
  {
    var values = new byte[6];
    Assert.Throws<ArgumentException>(() =>
      Converter.WriteBulk(values, new byte[6], 3, mode));
  }

  [Theory]
  [MemberData(nameof(AllModesMember))]
  public void ReadBulk_EmptyBuffer_NoOp(BigAndSmallEndianEncodingMode mode)
  {
    var result = Array.Empty<int>();
    Converter.ReadBulk(ReadOnlySpan<byte>.Empty, result, sizeof(int), mode);
    Assert.Empty(result);
  }

  [Theory]
  [MemberData(nameof(AllModesMember))]
  public void WriteBulk_EmptyBuffer_NoOp(BigAndSmallEndianEncodingMode mode)
  {
    Converter.WriteBulk(ReadOnlySpan<int>.Empty, Span<byte>.Empty, sizeof(int), mode);
  }

  [Theory]
  [MemberData(nameof(AllModesMember))]
  public void ApplyEndiannessPerElement_EmptyBuffer_NoOp(BigAndSmallEndianEncodingMode mode)
  {
    Converter.ApplyEndiannessPerElement(Span<byte>.Empty, 4, mode);
  }

  [Fact]
  public void ApplyEndiannessPerElement_SingleByteElement_NoOp()
  {
    var buffer = new byte[] { 0x01, 0x02, 0x03, 0x04 };
    var expected = (byte[])buffer.Clone();
    foreach (var mode in AllModes)
    {
      var copy = (byte[])buffer.Clone();
      Converter.ApplyEndiannessPerElement(copy, 1, mode);
      Assert.Equal(expected, copy);
    }
  }

  [Fact]
  public void ReadBulk_ElementSizeOne_CopiesAsIs()
  {
    byte[] source = [1, 2, 3, 4, 5];
    var result = new byte[5];
    foreach (var mode in AllModes)
    {
      Converter.ReadBulk(source, result, 1, mode);
      Assert.Equal(source, result);
    }
  }

  [Fact]
  public void ReadBulk_ExtraSourceBytes_OnlyReadsNeeded()
  {
    int[] expected = [0x04030201, 0x08070605];
    var source = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 0xFF, 0xFF };
    var result = new int[2];

    Converter.ReadBulk(source, result, sizeof(int), BigAndSmallEndianEncodingMode.DCBA);

    Assert.Equal(expected, result);
  }

  [Fact]
  public void ApplyEndiannessPerElement_InvalidMode_ThrowsArgumentOutOfRange()
  {
    Assert.Throws<ArgumentOutOfRangeException>(() =>
      Converter.ApplyEndiannessPerElement(new byte[4], 4, (BigAndSmallEndianEncodingMode)99));
  }

  #endregion

  #region SWAR 内核边界契约

  private static byte[] Pattern(int length)
  {
    var data = new byte[length];
    for (var i = 0; i < length; i++)
    {
      data[i] = (byte)(i * 7 + 1);
    }

    return data;
  }

  private static byte[] ViaPerElement(byte[] native, int elementSize, BigAndSmallEndianEncodingMode mode)
  {
    var result = (byte[])native.Clone();
    for (var i = 0; i + elementSize <= result.Length; i += elementSize)
    {
      result.AsSpan(i, elementSize).ApplyEndianness(mode);
    }

    return result;
  }

  private static byte[] ViaBulk(byte[] native, int elementSize, BigAndSmallEndianEncodingMode mode)
  {
    var result = new byte[native.Length];
    Converter.ReadBulk(native, result, elementSize, mode);
    return result;
  }

  private static string Hex(byte[] data) => Convert.ToHexString(data);

  /// <summary>
  ///   覆盖 SWAR 尾部：CDAB 一次处理 8 字节，长度非 8 的倍数时尾部走标量。
  ///   用各种 elementSize/count 精确命中「整 8 字节 + 残余尾部」。
  /// </summary>
  [Theory]
  [InlineData(2, 1)]  // 2  B：无完整 8 字节，全尾部
  [InlineData(2, 3)]  // 6  B
  [InlineData(2, 4)]  // 8  B：恰好一个 SWAR 块，无尾部
  [InlineData(2, 5)]  // 10 B：1 块 + 2 B 尾部
  [InlineData(2, 7)]  // 14 B：1 块 + 6 B 尾部
  [InlineData(2, 8)]  // 16 B：2 块
  [InlineData(2, 9)]  // 18 B：2 块 + 2 B 尾部
  [InlineData(2, 65)] // 130 B：16 块 + 2 B 尾部
  [InlineData(4, 3)]
  [InlineData(8, 1)]
  [InlineData(8, 12)]
  [InlineData(16, 3)]
  public void Kernel_Matches_PerElement_Across_Swar_Tail_Boundaries(int elementSize, int count)
  {
    var native = Pattern(elementSize * count);

    foreach (var mode in AllModes)
    {
      var expected = ViaPerElement(native, elementSize, mode);
      var actual = ViaBulk(native, elementSize, mode);

      Assert.True(
        expected.SequenceEqual(actual),
        $"elementSize={elementSize} count={count} mode={mode}\n  逐元素: {Hex(expected)}\n  整体  : {Hex(actual)}");
    }
  }

  /// <summary><c>elementSize == 2</c> 时 ABCD 与 CDAB 是同一操作，偶数长度下结果必须逐字节相同。</summary>
  /// <remarks>两者实现上共用同一个 SWAR 内核。</remarks>
  [Theory]
  [InlineData(2)]
  [InlineData(4)]
  [InlineData(10)]
  [InlineData(16)]
  [InlineData(64)]
  [InlineData(130)]
  public void ElementSize2_Abcd_Equals_Cdab(int length)
  {
    var native = Pattern(length);

    var abcd = (byte[])native.Clone();
    Converter.ApplyEndiannessPerElement(abcd, 2, BigAndSmallEndianEncodingMode.ABCD);

    var cdab = (byte[])native.Clone();
    Converter.ApplyEndiannessPerElement(cdab, 2, BigAndSmallEndianEncodingMode.CDAB);

    Assert.Equal(cdab, abcd);
  }

  /// <summary>非整倍数长度下逐元素推进：处理完所有完整元素后抛 <see cref="ArgumentOutOfRangeException" />，此前元素保持已改写。</summary>
  [Theory]
  [InlineData(2, 9, 8)]  // 2 B 元素、9 B：4 个完整元素（8 B）后抛
  [InlineData(2, 1, 0)]  // 连一个完整元素都放不下，改写 0 字节
  [InlineData(4, 6, 4)]  // 1 个完整元素（4 B）后抛
  [InlineData(4, 2, 0)]
  [InlineData(8, 12, 8)]
  [InlineData(6, 13, 12)] // 非 2 的幂尺寸：走通用路径，同样边改边抛
  public void NonMultipleLength_Throws_After_Modifying_Whole_Elements(
    int elementSize, int length, int modifiedBytes)
  {
    var native = Pattern(length);

    // 独立参考：用单元素 ApplyEndianness（另一条代码路径）只处理完整元素
    var expected = (byte[])native.Clone();
    for (var i = 0; i < length / elementSize; i++)
    {
      expected.AsSpan(i * elementSize, elementSize).ApplyEndianness(BigAndSmallEndianEncodingMode.ABCD);
    }

    var actual = (byte[])native.Clone();
    var ex = Assert.Throws<ArgumentOutOfRangeException>(() =>
      Converter.ApplyEndiannessPerElement(actual, elementSize, BigAndSmallEndianEncodingMode.ABCD));

    // 与切片越界抛出一致：ParamName 为空
    Assert.True(string.IsNullOrEmpty(ex.ParamName), $"ParamName 应为空，实际 \"{ex.ParamName}\"");

    // 抛异常前改写的字节数必须一致，尾部残缺元素保持原样
    Assert.Equal(expected, actual);

    // 确实改写了 modifiedBytes 个字节（防止"什么都没改"也蒙混过关）
    var changed = 0;
    for (var i = 0; i < length; i++)
    {
      if (native[i] != actual[i])
      {
        changed++;
      }
    }

    Assert.Equal(modifiedBytes, changed);
  }

  [Fact]
  public void OddBufferLength_Abcd_Throws_But_Cdab_TruncatesSilently()
  {
    const int length = 9; // 奇数，且非 8 的倍数

    // ABCD 抛异常，且已改写前 8 字节
    var abcd = Pattern(length);
    Assert.Throws<ArgumentOutOfRangeException>(() =>
      Converter.ApplyEndiannessPerElement(abcd, 2, BigAndSmallEndianEncodingMode.ABCD));

    var abcdExpected = Pattern(length);
    for (var i = 0; i + 2 <= length; i += 2)
    {
      (abcdExpected[i], abcdExpected[i + 1]) = (abcdExpected[i + 1], abcdExpected[i]);
    }

    Assert.Equal(abcdExpected, abcd);

    // CDAB 不抛异常，静默忽略尾部 1 字节
    var cdab = Pattern(length);
    Converter.ApplyEndiannessPerElement(cdab, 2, BigAndSmallEndianEncodingMode.CDAB);

    Assert.Equal(abcdExpected, cdab);              // 同一套前 8 字节改写
    Assert.Equal(Pattern(length)[8], cdab[8]);     // 尾字节原样保留
  }

  /// <summary>尾部处理必须避免越界读：长度等于或差 1 于 SWAR 宽度时同样安全。</summary>
  [Theory]
  [InlineData(7)]
  [InlineData(8)]
  [InlineData(9)]
  [InlineData(15)]
  [InlineData(16)]
  [InlineData(17)]
  public void Cdab_Handles_All_Lengths_Without_Overrun(int length)
  {
    var native = Pattern(length);
    var expected = (byte[])native.Clone();
    for (var i = 0; i + 2 <= length; i += 2)
    {
      (expected[i], expected[i + 1]) = (expected[i + 1], expected[i]);
    }

    var actual = (byte[])native.Clone();
    Converter.ApplyEndiannessPerElement(actual, 2, BigAndSmallEndianEncodingMode.CDAB);

    Assert.Equal(expected, actual);
  }

  #endregion
}
