using Sb.Extensions.System.Buffers;
using Xunit;

namespace SbBitConverter.Tests.Tests;

public class ConcurrentFixedSizeRingBufferTests
{
  [Fact]
  public void AddLast_ThenCount()
  {
    var buffer = new ConcurrentFixedSizeRingBuffer<int>(16);
    buffer.AddLast(1);
    buffer.AddLast(2);
    Assert.Equal(2, buffer.Count);
  }

  [Fact]
  public void AddLast_ThenIndexer()
  {
    var buffer = new ConcurrentFixedSizeRingBuffer<int>(16);
    buffer.AddLast(10);
    buffer.AddLast(20);
    Assert.Equal(10, buffer[0]);
    Assert.Equal(20, buffer[1]);
  }

  [Fact]
  public void IsEmpty_InitiallyTrue()
  {
    var buffer = new ConcurrentFixedSizeRingBuffer<int>(8);
    Assert.True(buffer.IsEmpty);
  }

  [Fact]
  public void IsFull_WhenFull()
  {
    var buffer = new ConcurrentFixedSizeRingBuffer<int>(8);
    for (var i = 0; i < buffer.Capacity; i++)
    {
      buffer.AddLast(i);
    }

    Assert.True(buffer.IsFull);
  }

  [Fact]
  public void Capacity_Correct()
  {
    var buffer = new ConcurrentFixedSizeRingBuffer<int>(64);
    Assert.True(buffer.Capacity >= 64);
  }

  [Fact]
  public void AddFirst_ThenCount()
  {
    var buffer = new ConcurrentFixedSizeRingBuffer<int>(16);
    buffer.AddFirst(1);
    buffer.AddFirst(2);
    Assert.Equal(2, buffer.Count);
    Assert.Equal(2, buffer[0]);
  }

  [Fact]
  public void AddLastRange_ThenToArray()
  {
    var buffer = new ConcurrentFixedSizeRingBuffer<int>(16);
    buffer.AddLastRange([1, 2, 3]);
    Assert.Equal([1, 2, 3], buffer.ToArray());
  }

  [Fact]
  public void RemoveFirst_ReturnsValue()
  {
    var buffer = new ConcurrentFixedSizeRingBuffer<int>(16);
    buffer.AddLast(1);
    buffer.AddLast(2);
    var removed = buffer.RemoveFirst();
    Assert.Equal(1, removed);
    Assert.Equal(1, buffer.Count);
  }

  [Fact]
  public void RemoveLast_ReturnsValue()
  {
    var buffer = new ConcurrentFixedSizeRingBuffer<int>(16);
    buffer.AddLast(1);
    buffer.AddLast(2);
    var removed = buffer.RemoveLast();
    Assert.Equal(2, removed);
    Assert.Equal(1, buffer.Count);
  }

  [Fact]
  public void RemoveFirst_N()
  {
    var buffer = new ConcurrentFixedSizeRingBuffer<int>(16);
    buffer.AddLastRange([1, 2, 3, 4, 5]);
    buffer.RemoveFirst(2);
    Assert.Equal(3, buffer.Count);
    Assert.Equal(3, buffer[0]);
  }

  [Fact]
  public void RemoveLast_N()
  {
    var buffer = new ConcurrentFixedSizeRingBuffer<int>(16);
    buffer.AddLastRange([1, 2, 3, 4, 5]);
    buffer.RemoveLast(3);
    Assert.Equal(2, buffer.Count);
  }

  [Fact]
  public void Clear_Resets()
  {
    var buffer = new ConcurrentFixedSizeRingBuffer<int>(16);
    buffer.AddLastRange([1, 2, 3]);
    buffer.Clear();
    Assert.True(buffer.IsEmpty);
    Assert.Equal(0, buffer.Count);
  }

  [Fact]
  public void IndexOf_Found()
  {
    var buffer = new ConcurrentFixedSizeRingBuffer<int>(16);
    buffer.AddLastRange([10, 20, 30]);
    Assert.Equal(1, buffer.IndexOf(20));
  }

  [Fact]
  public void IndexOf_NotFound()
  {
    var buffer = new ConcurrentFixedSizeRingBuffer<int>(16);
    buffer.AddLastRange([10, 20]);
    Assert.Equal(-1, buffer.IndexOf(99));
  }

  [Fact]
  public void Contains_Correct()
  {
    var buffer = new ConcurrentFixedSizeRingBuffer<int>(16);
    buffer.AddLast(42);
    Assert.True(buffer.Contains(42));
    Assert.False(buffer.Contains(99));
  }

  [Fact]
  public void WrittenSpan_NonEmpty()
  {
    var buffer = new ConcurrentFixedSizeRingBuffer<int>(16);
    buffer.AddLastRange([1, 2, 3]);
    var span = buffer.WrittenSpan;
    Assert.Equal(3, span.Length);
  }
}
