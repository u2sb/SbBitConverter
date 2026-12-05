using Sb.Extensions.System.Buffers;
using Xunit;

namespace SbBitConverter.Tests.Tests;

public class AsyncFixedSizeRingBufferTests
{
  [Fact]
  public async Task LockAsync_ReturnsHandle()
  {
    using var buffer = new AsyncFixedSizeRingBuffer<int>(16);
    await using var handle = await buffer.LockAsync();
    Assert.True(handle.Buffer.Capacity >= 1);
  }

  [Fact]
  public async Task LockAsync_AccessBuffer()
  {
    using var buffer = new AsyncFixedSizeRingBuffer<int>(16);
    await using (var handle = await buffer.LockAsync())
    {
      handle.Buffer.AddLast(42);
    }

    await using (var handle = await buffer.LockAsync())
    {
      Assert.Equal(1, handle.Buffer.Count);
      Assert.Equal(42, handle.Buffer[0]);
    }
  }

  [Fact]
  public async Task Lock_Sync_AccessBuffer()
  {
    using var buffer = new AsyncFixedSizeRingBuffer<int>(16);
    await using (var handle = buffer.Lock())
    {
      handle.Buffer.AddLast(100);
    }

    await using (var handle = buffer.Lock())
    {
      Assert.Equal(1, handle.Buffer.Count);
      Assert.Equal(100, handle.Buffer[0]);
    }
  }

  [Fact]
  public void Capacity_Matches()
  {
    using var buffer = new AsyncFixedSizeRingBuffer<int>(64);
    Assert.True(buffer.Capacity >= 64);
  }

  [Fact]
  public void Dispose_CanBeCalled()
  {
    using var buffer = new AsyncFixedSizeRingBuffer<int>(8);
    buffer.Dispose();
  }

  [Fact]
  public async Task DisposeAsync_CanBeCalled()
  {
    using var buffer = new AsyncFixedSizeRingBuffer<int>(8);
    await buffer.DisposeAsync();
  }
}
