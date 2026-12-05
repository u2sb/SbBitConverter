using Sb.Extensions.System;
using Xunit;

namespace SbBitConverter.Tests.Tests;

/// <summary>验证 <see cref="BitSpanExtensions" /> 对 Span、ReadOnlySpan、Memory、ReadOnlyMemory 的零拷贝位视图转换。</summary>
public class BitSpanExtensionsTests
{
  #region AsBitSpan（Span）

  [Fact]
  public void AsBitSpan_Span_WholeBuffer()
  {
    var buffer = new byte[] { 0xCD, 0x01 };

    var view = buffer.AsSpan().AsBitSpan();

    Assert.Equal(16, view.Length);
    Assert.Equal(0, view.StartBitOffset);
    Assert.True(view.Get(0));
    Assert.True(view.Get(8));
  }

  [Fact]
  public void AsBitSpan_Span_WithBitCountAndOffset()
  {
    var buffer = new byte[4];

    var view = buffer.AsSpan().AsBitSpan(bitCount: 10, startBitOffset: 3);

    Assert.Equal(10, view.Length);
    Assert.Equal(3, view.StartBitOffset);
    Assert.Equal(2, view.ByteLength);

    view.Set(0, true); // 绝对 bit3
    Assert.Equal(0x08, buffer[0]);
  }

  [Fact]
  public void AsBitSpan_Span_InsufficientBuffer_Throws()
  {
    Assert.Throws<ArgumentException>(() => new byte[1].AsSpan().AsBitSpan(bitCount: 9));
  }

  #endregion

  #region AsBitSpan（ReadOnlySpan）

  [Fact]
  public void AsBitSpan_ReadOnlySpan_WholeBuffer()
  {
    ReadOnlySpan<byte> buffer = new byte[] { 0xCD, 0x01 };

    var view = buffer.AsBitSpan();

    Assert.Equal(16, view.Length);
    Assert.True(view.Get(0));
    Assert.False(view.Get(1));
  }

  [Fact]
  public void AsBitSpan_ReadOnlySpan_WithBitCountAndOffset()
  {
    ReadOnlySpan<byte> buffer = new byte[] { 0xCD, 0x01 };

    var view = buffer.AsBitSpan(bitCount: 8, startBitOffset: 4);

    Assert.Equal(8, view.Length);
    Assert.Equal(4, view.StartBitOffset);
    Assert.False(view.Get(0)); // 绝对 bit4 of 0xCD
    Assert.True(view.Get(3));  // 绝对 bit7
  }

  #endregion

  #region AsBitSpan（Memory / ReadOnlyMemory）

  [Fact]
  public void AsBitSpan_Memory_WholeMemory()
  {
    var buffer = new byte[] { 0xCD, 0x01 };
    var memory = buffer.AsMemory();

    var view = memory.AsBitSpan();

    Assert.Equal(16, view.Length);
    view.Set(1, true); // 0xCD 的 bit1 由 0 置 1。
    Assert.Equal(0xCF, buffer[0]);
  }

  [Fact]
  public void AsBitSpan_ReadOnlyMemory_WholeMemory()
  {
    ReadOnlyMemory<byte> memory = new byte[] { 0xCD, 0x01 };

    var view = memory.AsBitSpan();

    Assert.Equal(16, view.Length);
    Assert.True(view.Get(0));
    Assert.True(view.Get(8));
  }

  #endregion

  #region AsBitMemory

  [Fact]
  public void AsBitMemory_Default_UsesWholeMemory()
  {
    var buffer = new byte[] { 0xCD, 0x01 };
    var memory = buffer.AsMemory();

    var view = memory.AsBitMemory();

    Assert.Equal(16, view.Length);
    Assert.Equal(0, view.StartBitOffset);
    Assert.True(view.Get(0));

    view.Set(1, true);
    Assert.Equal(0xCF, buffer[0]);
  }

  [Fact]
  public void AsBitMemory_WithBitCountAndOffset()
  {
    var buffer = new byte[4];

    var view = buffer.AsMemory().AsBitMemory(bitCount: 10, startBitOffset: 3);

    Assert.Equal(10, view.Length);
    Assert.Equal(3, view.StartBitOffset);
    Assert.Equal(2, view.ByteLength);

    view.Set(0, true); // 绝对 bit3
    Assert.Equal(0x08, buffer[0]);
  }

  [Fact]
  public void AsBitMemory_NegativeBitCount_UsesWholeMemory()
  {
    var view = new byte[2].AsMemory().AsBitMemory(bitCount: -1);

    Assert.Equal(16, view.Length);
  }

  [Fact]
  public void AsBitMemory_NegativeBitCountWithOffset_Throws()
  {
    var exception = Assert.Throws<ArgumentOutOfRangeException>(
      () => new byte[2].AsMemory().AsBitMemory(bitCount: -1, startBitOffset: 4));

    Assert.Equal("startBitOffset", exception.ParamName);
  }

  #endregion

  #region 空缓冲 / 零拷贝

  [Fact]
  public void EmptyBuffers_ProduceEmptyViews()
  {
    Assert.True(Array.Empty<byte>().AsSpan().AsBitSpan().IsEmpty);
    Assert.True(Array.Empty<byte>().AsSpan().AsBitSpan(bitCount: 0).IsEmpty);
    Assert.True(Array.Empty<byte>().AsMemory().AsBitSpan().IsEmpty);
    Assert.True(Array.Empty<byte>().AsMemory().AsBitMemory().IsEmpty);
    Assert.True(((ReadOnlySpan<byte>)Array.Empty<byte>()).AsBitSpan().IsEmpty);
    Assert.True(((ReadOnlyMemory<byte>)Array.Empty<byte>()).AsBitSpan().IsEmpty);

    Assert.Empty(Array.Empty<byte>().AsMemory().AsBitMemory().ToBoolArray());
  }

  [Fact]
  public void ZeroCopy_SpanViewAndMemoryViewShareStorage()
  {
    var buffer = new byte[2];
    var spanView = buffer.AsSpan().AsBitSpan();
    var memoryView = buffer.AsMemory().AsBitMemory();

    spanView.Set(0, true);
    Assert.True(memoryView.Get(0));

    memoryView.Set(9, true);
    Assert.True(spanView.Get(9));

    Assert.Equal(new byte[] { 0x01, 0x02 }, buffer);
  }

  [Fact]
  public void ZeroCopy_ReadOnlyViewsSeeBufferChanges()
  {
    var buffer = new byte[] { 0x00 };
    var spanView = ((ReadOnlySpan<byte>)buffer).AsBitSpan();
    var memoryView = ((ReadOnlyMemory<byte>)buffer).AsBitSpan();

    buffer[0] = 0xFF;

    Assert.True(spanView.Get(0));
    Assert.True(memoryView.Get(7));
  }

  #endregion
}
