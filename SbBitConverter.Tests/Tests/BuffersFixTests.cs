using Sb.Extensions.System;
using Sb.Extensions.System.Buffers;
using Xunit;

namespace SbBitConverter.Tests.Tests;

/// <summary><see cref="PooledBufferWriter" /> 的 <c>Advance</c> 契约、Dispose 闸门与构造校验。</summary>
[Collection(B1FixCollections.Name)]
public sealed class PooledBufferWriterFixTests
{
  [Fact]
  public void Advance_Negative_Throws()
  {
    using var writer = new PooledBufferWriter(64);

    Assert.Throws<ArgumentOutOfRangeException>(() => writer.Advance(-1));
    Assert.Equal(0, writer.WrittenCount);
  }

  [Fact]
  public void Advance_BeyondCapacity_Throws()
  {
    using var writer = new PooledBufferWriter(16);

    Assert.Throws<InvalidOperationException>(() => writer.Advance(1_000_000));
    Assert.Equal(0, writer.WrittenCount);
  }

  [Fact]
  public void AfterDispose_AllEntryPoints_ThrowObjectDisposed()
  {
    var writer = new PooledBufferWriter(64);
    writer.Dispose();

    Assert.Throws<ObjectDisposedException>(() =>
    {
      writer.GetSpan(1);
    });
    Assert.Throws<ObjectDisposedException>(() =>
    {
      writer.GetMemory(1);
    });
    Assert.Throws<ObjectDisposedException>(() => writer.Advance(1));
    Assert.Throws<ObjectDisposedException>(() =>
    {
      _ = writer.WrittenMemory;
    });
    Assert.Throws<ObjectDisposedException>(() =>
    {
      var span = writer.WrittenSpan;
      _ = span.Length;
    });
    Assert.Throws<ObjectDisposedException>(() =>
    {
      _ = writer.RawBuffer;
    });
  }

  [Fact]
  public void Constructor_NonPositiveLength_Throws()
  {
    Assert.Throws<ArgumentOutOfRangeException>(() => new PooledBufferWriter(0));
    Assert.Throws<ArgumentOutOfRangeException>(() => new PooledBufferWriter(-1));
  }

  [Fact]
  public void GetSpan_NegativeSizeHint_Throws()
  {
    using var writer = new PooledBufferWriter(64);

    Assert.Throws<ArgumentOutOfRangeException>(() =>
    {
      writer.GetSpan(-1);
    });
  }

  /// <summary><c>ClearOnDispose</c> 为 true 时归还前清零（默认 false）。</summary>
  [Fact]
  public void ClearOnDispose_ZeroesBuffer()
  {
    var writer = new PooledBufferWriter(64);
    var raw = writer.RawBuffer;
    Array.Fill(raw, (byte)0xAA);

    writer.ClearOnDispose = true;
    writer.Dispose();

    Assert.All(raw, static b => Assert.Equal((byte)0, b));
  }

  /// <summary>默认不清零：保持热路径零成本。</summary>
  [Fact]
  public void DefaultDispose_DoesNotClearBuffer()
  {
    var writer = new PooledBufferWriter(64);
    var raw = writer.RawBuffer;
    Array.Fill(raw, (byte)0xAA);

    writer.Dispose();

    Assert.Equal(0xAA, raw[0]);
  }
}

/// <summary><see cref="PooledBytes" /> 构造校验与并发归还闸门；<c>ClearOnDispose</c> 语义。</summary>
[Collection(B1FixCollections.Name)]
public sealed class PooledBytesFixTests
{
  [Fact]
  public void Constructor_LengthOutOfRange_Throws()
  {
    Assert.Throws<ArgumentOutOfRangeException>(() => new PooledBytes(new byte[4], 10));
    Assert.Throws<ArgumentOutOfRangeException>(() => new PooledBytes(new byte[4], -1));
    Assert.Throws<ArgumentNullException>(() => new PooledBytes(null!, 0));
  }

  [Fact]
  public void Span_AfterDispose_ThrowsObjectDisposed()
  {
    var pooled = new PooledBytes(SbArrayPool.Rent(16), 16);
    pooled.Dispose();

    Assert.Throws<ObjectDisposedException>(() =>
    {
      var span = pooled.Span;
      _ = span.Length;
    });
  }

  /// <summary><c>ClearOnDispose</c> 为 true 时归还前清零。</summary>
  [Fact]
  public void ClearOnDispose_ZeroesBuffer()
  {
    var buffer = SbArrayPool.Rent(64);
    Array.Fill(buffer, (byte)0xAA);

    var pooled = new PooledBytes(buffer, buffer.Length) { ClearOnDispose = true };
    pooled.Dispose();

    Assert.All(buffer, static b => Assert.Equal((byte)0, b));
  }

  /// <summary>两个线程同时对同一 <see cref="PooledBytes" /> 调用 <c>Dispose</c> 时只能归还一次，否则池中会出现重复条目。</summary>
  /// <remarks>归还必须原子地取走内部缓冲；先读取再置空会让两个线程先后归还同一数组。</remarks>
  [Fact]
  public async Task ConcurrentDispose_ReturnsOnce()
  {
    const int rounds = 2_000;
    using var barrier = new Barrier(2);
    PooledBytes? shared = null;

    void Worker(bool isProducer)
    {
      for (var round = 0; round < rounds; round++)
      {
        if (isProducer)
        {
          Volatile.Write(ref shared, new PooledBytes(SbArrayPool.Rent(64), 64));
        }

        barrier.SignalAndWait(TimeSpan.FromSeconds(15));
        Volatile.Read(ref shared)!.Dispose();
        barrier.SignalAndWait(TimeSpan.FromSeconds(15));
      }
    }

    var producer = Task.Factory.StartNew(
      () => Worker(true),
      CancellationToken.None,
      TaskCreationOptions.LongRunning,
      TaskScheduler.Default);
    var consumer = Task.Factory.StartNew(
      () => Worker(false),
      CancellationToken.None,
      TaskCreationOptions.LongRunning,
      TaskScheduler.Default);

    await Task.WhenAll(producer, consumer).WaitAsync(TimeSpan.FromSeconds(120));

    // 连续两次 Rent 应返回不同数组，否则说明池内出现重复条目。
    var first = SbArrayPool.Rent(64);
    var second = SbArrayPool.Rent(64);
    try
    {
      Assert.NotSame(first, second);
    }
    finally
    {
      SbArrayPool.Return(first);
      SbArrayPool.Return(second);
    }
  }
}

/// <summary><see cref="SbArrayPool" /> 的清零归还重载。</summary>
[Collection(B1FixCollections.Name)]
public sealed class SbArrayPoolFixTests
{
  [Fact]
  public void Return_ClearArray_ZeroesBuffer()
  {
    var buffer = SbArrayPool.Rent(64);
    Array.Fill(buffer, (byte)0xAA);

    SbArrayPool.Return(buffer, clearArray: true);

    Assert.All(buffer, static b => Assert.Equal((byte)0, b));
  }

  [Fact]
  public void Return_Default_DoesNotClear()
  {
    var buffer = SbArrayPool.Rent(64);
    Array.Fill(buffer, (byte)0xAA);

    SbArrayPool.Return(buffer);

    Assert.Equal(0xAA, buffer[0]);
  }

  [Fact]
  public void Return_NullOrEmpty_WithClearArray_NoException()
  {
    SbArrayPool.Return(null, clearArray: true);
    SbArrayPool.Return([], clearArray: true);
  }
}
