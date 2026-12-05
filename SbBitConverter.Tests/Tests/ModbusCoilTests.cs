using Xunit;
using Sb.Extensions.System;

namespace SbBitConverter.Tests.Tests;

/// <summary>以硬编码 Modbus 报文验证 LSB0 位视图：位索引为 <c>bit i = storage[i&gt;&gt;3] 的第 (i&amp;7) 位</c>，首个线圈对应首字节最低位，末字节高位为 padding。</summary>
/// <remarks>比较使用硬编码期望字节或逐位参考实现，不以 API round-trip 自证。</remarks>
public class ModbusCoilTests
{
  /// <summary>FC03/FC01 读响应示例：16 个线圈的位图（0xCD, 0x01）。</summary>
  private static readonly bool[] s_responseCoils =
  [
    true,  false, true,  true,  false, false, true,  true,   // 0xCD = 1100 1101（LSB0）
    true,  false, false, false, false, false, false, false   // 0x01
  ];

  /// <summary>10 个线圈示例：打包后 = 0xCD, 0x02（末字节仅低 2 位有效）。</summary>
  private static readonly bool[] s_tenCoils =
  [
    true, false, true, true, false, false, true, true, // 首字节 0xCD
    false, true                                       // 末字节 bit0 为 0、bit1 为 1，值为 0x02。
  ];

  #region FC01/FC03 读响应

  [Fact]
  public void ReadResponse_Cd01_16Coils_ExpectedBits()
  {
    var response = new byte[] { 0xCD, 0x01 };

    var coils = new BitSpan(response.AsSpan());

    Assert.Equal(16, coils.Length);
    for (var i = 0; i < 16; i++)
    {
      Assert.Equal(s_responseCoils[i], coils.Get(i));
    }

    Assert.Equal(s_responseCoils, coils.ToBoolArray());
  }

  [Fact]
  public void ReadOnlyResponse_Cd01_16Coils_ExpectedBits()
  {
    var response = new byte[] { 0xCD, 0x01 };

    var coils = new ReadOnlyBitSpan(response.AsSpan());

    Assert.Equal(s_responseCoils, coils.ToBoolArray());
  }

  #endregion

  #region FC15 写请求：10 个线圈打包 / 解包

  [Fact]
  public void Pack10Coils_Fc15Payload_FirstCoilAtBit0_LastByteOnlyLow2Bits()
  {
    var payload = new byte[2];
    var coils = new BitSpan(payload.AsSpan(), bitCount: 10);

    for (var i = 0; i < s_tenCoils.Length; i++)
    {
      coils[i] = s_tenCoils[i];
    }

    Assert.Equal(new byte[] { 0xCD, 0x02 }, payload);
    Assert.Equal(0, payload[1] & 0xFC); // padding bit2..7 必须为 0
  }

  [Fact]
  public void Unpack10Coils_FromPayload_WriteBits_EachBitMatches()
  {
    var payload = new byte[] { 0xCD, 0x02 };
    var buffer = new byte[] { 0xAA, 0xAA };
    var coils = new BitSpan(buffer.AsSpan(), bitCount: 10);

    coils.WriteBits(payload, bitOffset: 0, bitCount: 10);

    for (var i = 0; i < s_tenCoils.Length; i++)
    {
      Assert.Equal(s_tenCoils[i], coils.Get(i));
    }

    // 视图外 padding（bit10..15）保留原 0xAA 位；末字节因此仍为 0xAA。
    Assert.Equal(new byte[] { 0xCD, 0xAA }, buffer);
  }

  [Fact]
  public void WriteBits_AtBitOffset4_10Coils_AbsolutePayload()
  {
    var payload = new byte[] { 0xCD, 0x02 };
    var buffer = new byte[2];
    var view = new BitSpan(buffer.AsSpan());

    view.WriteBits(payload, bitOffset: 4, bitCount: 10);

    // 载荷 bit0..9 对应视图绝对 bit4..13。
    Assert.Equal(new byte[] { 0xD0, 0x2C }, buffer);
  }

  [Fact]
  public void CopyBits_10CoilsToTargetPrefilled0xAA_PaddingPreserved()
  {
    var source = new byte[] { 0xCD, 0x01 }; // 响应位图（bit8=1, bit9=0）
    var view = new BitSpan(source.AsSpan());
    var destination = new byte[] { 0xAA, 0xAA };

    view.CopyBits(destination, bitOffset: 0, bitCount: 10);

    // 低 10 位被覆盖；bit10..15 保留 0xAA 的 0,1,0,1,0,1。
    Assert.Equal(new byte[] { 0xCD, 0xA9 }, destination);
  }

  #endregion

  #region 非 8 倍数 / startBitOffset 0..7 / Slice 与逐位参考一致

  [Theory]
  [InlineData(1)]
  [InlineData(3)]
  [InlineData(7)]
  [InlineData(9)]
  [InlineData(15)]
  public void NonMultipleBitCounts_AllStartBitOffsets_MatchReference(int bitCount)
  {
    for (var startBitOffset = 0; startBitOffset < 8; startBitOffset++)
    {
      var byteCount = (startBitOffset + bitCount + 7) >> 3;
      var buffer = new byte[byteCount];
      for (var i = 0; i < buffer.Length; i++)
      {
        buffer[i] = 0xA5;
      }

      var original = (byte[])buffer.Clone();
      var view = new BitSpan(buffer.AsSpan(), bitCount, startBitOffset);

      var values = new bool[bitCount];
      for (var i = 0; i < bitCount; i++)
      {
        values[i] = ((i * 7) + (bitCount * 3) + startBitOffset) % 5 < 2;
        view[i] = values[i];
      }

      // 视图内逐位与期望值一致。
      for (var i = 0; i < bitCount; i++)
      {
        Assert.Equal(values[i], view.Get(i));
      }

      // 全缓冲逐位参考：视图内 = values，视图外 = 原始 0xA5 位。
      for (var absolute = 0; absolute < buffer.Length * 8; absolute++)
      {
        var expected = absolute >= startBitOffset && absolute < startBitOffset + bitCount
          ? values[absolute - startBitOffset]
          : BitTestSupport.RawGet(original, absolute);
        Assert.Equal(expected, BitTestSupport.RawGet(buffer, absolute));
      }

      // Slice 后与参考一致，并通过 slice 写回。
      var sliceStart = bitCount / 3;
      var sliceLength = bitCount - sliceStart;
      var slice = view.Slice(sliceStart, sliceLength);
      Assert.Equal(sliceLength, slice.Length);
      for (var i = 0; i < sliceLength; i++)
      {
        Assert.Equal(values[sliceStart + i], slice.Get(i));
      }

      var flipped = !values[sliceStart];
      slice.Set(0, flipped);
      values[sliceStart] = flipped;
      for (var i = 0; i < bitCount; i++)
      {
        Assert.Equal(values[i], view.Get(i));
      }

      for (var absolute = startBitOffset; absolute < startBitOffset + bitCount; absolute++)
      {
        Assert.Equal(values[absolute - startBitOffset], BitTestSupport.RawGet(buffer, absolute));
      }
    }
  }

  [Theory]
  [InlineData(1)]
  [InlineData(7)]
  [InlineData(9)]
  [InlineData(15)]
  public void CopyBits_VariousRanges_MatchReference(int bitCount)
  {
    for (var startBitOffset = 0; startBitOffset < 8; startBitOffset++)
    {
      var byteCount = (startBitOffset + bitCount + 7) >> 3;
      var buffer = new byte[byteCount];
      for (var i = 0; i < buffer.Length; i++)
      {
        buffer[i] = (byte)(0x36 + (i * 17));
      }

      var view = new BitSpan(buffer.AsSpan(), bitCount, startBitOffset);

      foreach (var bitOffset in new[] { 0, bitCount / 2 })
      {
        var copyCount = bitCount - bitOffset;
        var destination = new byte[(copyCount + 7) >> 3];
        for (var i = 0; i < destination.Length; i++)
        {
          destination[i] = 0xAA;
        }

        var expected = (byte[])destination.Clone();
        for (var j = 0; j < copyCount; j++)
        {
          BitTestSupport.RefSet(
            expected, 0, j, BitTestSupport.RefGet(buffer, startBitOffset, bitOffset + j));
        }

        view.CopyBits(destination, bitOffset, copyCount);

        Assert.Equal(expected, destination);
      }
    }
  }

  [Theory]
  [InlineData(1)]
  [InlineData(7)]
  [InlineData(9)]
  [InlineData(15)]
  public void WriteBits_VariousRanges_MatchReference(int bitCount)
  {
    for (var startBitOffset = 0; startBitOffset < 8; startBitOffset++)
    {
      var byteCount = (startBitOffset + bitCount + 7) >> 3;
      var buffer = new byte[byteCount];
      for (var i = 0; i < buffer.Length; i++)
      {
        buffer[i] = 0xA5;
      }

      var view = new BitSpan(buffer.AsSpan(), bitCount, startBitOffset);

      var source = new byte[(bitCount + 7) >> 3];
      for (var i = 0; i < source.Length; i++)
      {
        source[i] = (byte)(0x5A ^ (i * 31));
      }

      var expected = (byte[])buffer.Clone();
      for (var j = 0; j < bitCount; j++)
      {
        BitTestSupport.RefSet(
          expected, startBitOffset, j, BitTestSupport.RawGet(source, j));
      }

      view.WriteBits(source, bitOffset: 0, bitCount: bitCount);

      Assert.Equal(expected, buffer);
    }
  }

  [Fact]
  public void Slice_OfResponse_ReadWriteMatchesReference()
  {
    var buffer = new byte[] { 0xCD, 0x01 };
    var view = new BitSpan(buffer.AsSpan());

    var slice = view.Slice(3, 5); // 绝对 bit3..7 为 1,0,0,1,1。

    Assert.Equal(new bool[] { true, false, false, true, true }, slice.ToBoolArray());

    slice.Set(0, false); // 绝对 bit3 清零：0xCD & ~0x08 = 0xC5
    Assert.Equal(0xC5, buffer[0]);
    Assert.False(view.Get(3));
  }

  #endregion
}
