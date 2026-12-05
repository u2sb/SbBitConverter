using Sb.Extensions.System.Buffers;
using Xunit;

namespace SbBitConverter.Tests.Tests;

public class FixedSizeRingBufferTests
{
  [Fact]
  public void Constructor_Default()
  {
    var buffer = new FixedSizeRingBuffer<int>();
    Assert.True(buffer.Capacity >= 1024);
    Assert.True(buffer.IsEmpty);
    Assert.False(buffer.IsFull);
    Assert.Equal(0, buffer.Count);
  }

  [Fact]
  public void Constructor_InvalidCapacity_Throws()
  {
    Assert.Throws<ArgumentOutOfRangeException>(() => new FixedSizeRingBuffer<int>(0));
    Assert.Throws<ArgumentOutOfRangeException>(() => new FixedSizeRingBuffer<int>(-1));
  }

  [Fact]
  public void AddLast_ThenIndexer()
  {
    var buffer = new FixedSizeRingBuffer<int>(16);
    buffer.AddLast(10);
    buffer.AddLast(20);
    buffer.AddLast(30);
    Assert.Equal(3, buffer.Count);
    Assert.Equal(10, buffer[0]);
    Assert.Equal(20, buffer[1]);
    Assert.Equal(30, buffer[2]);
  }

  [Fact]
  public void AddLast_BeyondCapacity_Overwrites()
  {
    var buffer = new FixedSizeRingBuffer<int>(8);
    for (var i = 0; i < 12; i++)
    {
      buffer.AddLast(i);
    }

    Assert.Equal(8, buffer.Count);
    Assert.Equal(4, buffer[0]);
    Assert.Equal(11, buffer[7]);
  }

  [Fact]
  public void AddFirst_ThenIndexer()
  {
    var buffer = new FixedSizeRingBuffer<int>(16);
    buffer.AddFirst(1);
    buffer.AddFirst(2);
    Assert.Equal(2, buffer.Count);
    Assert.Equal(2, buffer[0]);
    Assert.Equal(1, buffer[1]);
  }

  [Fact]
  public void AddFirst_WhenFull_KeepsCapacity()
  {
    var buffer = new FixedSizeRingBuffer<int>(8);
    for (var i = 0; i < 12; i++)
    {
      buffer.AddFirst(i);
    }

    Assert.Equal(8, buffer.Count);
  }

  [Fact]
  public void AddLastRange_Simple()
  {
    var buffer = new FixedSizeRingBuffer<int>(16);
    buffer.AddLastRange([1, 2, 3, 4, 5]);
    Assert.Equal(5, buffer.Count);
    Assert.Equal(1, buffer[0]);
    Assert.Equal(5, buffer[4]);
  }

  [Fact]
  public void AddLastRange_LargerThanCapacity()
  {
    var buffer = new FixedSizeRingBuffer<int>(8);
    buffer.AddLastRange(Enumerable.Range(1, 20).ToArray());
    Assert.Equal(8, buffer.Count);
  }

  [Fact]
  public void AddLastRange_Empty_NoOp()
  {
    var buffer = new FixedSizeRingBuffer<int>(8);
    buffer.AddLastRange([]);
    Assert.True(buffer.IsEmpty);
  }

  [Fact]
  public void RemoveFirst_ReturnsAndUpdates()
  {
    var buffer = new FixedSizeRingBuffer<int>(16);
    buffer.AddLast(1);
    buffer.AddLast(2);
    buffer.AddLast(3);
    var removed = buffer.RemoveFirst();
    Assert.Equal(1, removed);
    Assert.Equal(2, buffer.Count);
    Assert.Equal(2, buffer[0]);
  }

  [Fact]
  public void RemoveFirst_Empty_Throws() =>
    Assert.Throws<InvalidOperationException>(() => new FixedSizeRingBuffer<int>(8).RemoveFirst());

  [Fact]
  public void RemoveFirst_N()
  {
    var buffer = new FixedSizeRingBuffer<int>(16);
    buffer.AddLastRange([1, 2, 3, 4, 5]);
    buffer.RemoveFirst(2);
    Assert.Equal(3, buffer.Count);
    Assert.Equal(3, buffer[0]);
  }

  [Fact]
  public void RemoveLast_ReturnsAndUpdates()
  {
    var buffer = new FixedSizeRingBuffer<int>(16);
    buffer.AddLast(1);
    buffer.AddLast(2);
    buffer.AddLast(3);
    var removed = buffer.RemoveLast();
    Assert.Equal(3, removed);
    Assert.Equal(2, buffer.Count);
  }

  [Fact]
  public void RemoveLast_Empty_Throws() =>
    Assert.Throws<InvalidOperationException>(() => new FixedSizeRingBuffer<int>(8).RemoveLast());

  [Fact]
  public void RemoveLast_N()
  {
    var buffer = new FixedSizeRingBuffer<int>(16);
    buffer.AddLastRange([1, 2, 3, 4]);
    buffer.RemoveLast(2);
    Assert.Equal(2, buffer.Count);
    Assert.Equal(1, buffer[0]);
    Assert.Equal(2, buffer[1]);
  }

  [Fact]
  public void Clear_ResetsBuffer()
  {
    var buffer = new FixedSizeRingBuffer<int>(8);
    buffer.AddLastRange([1, 2, 3]);
    buffer.Clear();
    Assert.True(buffer.IsEmpty);
    Assert.Equal(0, buffer.Count);
  }

  [Fact]
  public void IndexOf_Found()
  {
    var buffer = new FixedSizeRingBuffer<int>(8);
    buffer.AddLastRange([10, 20, 30]);
    Assert.Equal(1, buffer.IndexOf(20));
  }

  [Fact]
  public void IndexOf_NotFound()
  {
    var buffer = new FixedSizeRingBuffer<int>(8);
    buffer.AddLastRange([10, 20]);
    Assert.Equal(-1, buffer.IndexOf(99));
  }

  [Fact]
  public void Contains_True()
  {
    var buffer = new FixedSizeRingBuffer<int>(8);
    buffer.AddLast(42);
    Assert.True(buffer.Contains(42));
  }

  [Fact]
  public void Contains_False()
  {
    var buffer = new FixedSizeRingBuffer<int>(8);
    buffer.AddLast(42);
    Assert.False(buffer.Contains(99));
  }

  [Fact]
  public void Indexer_OutOfRange_Throws()
  {
    var buffer = new FixedSizeRingBuffer<int>(8);
    buffer.AddLast(1);
    Assert.Throws<ArgumentOutOfRangeException>(() => buffer[1]);
    Assert.Throws<ArgumentOutOfRangeException>(() => buffer[-1]);
  }

  [Fact]
  public void ToArray_ReturnsCorrectOrder()
  {
    var buffer = new FixedSizeRingBuffer<int>(8);
    buffer.AddLastRange([1, 2, 3]);
    var arr = buffer.ToArray();
    Assert.Equal([1, 2, 3], arr);
  }

  [Fact]
  public void ToArray_Empty_ReturnsEmpty()
  {
    var buffer = new FixedSizeRingBuffer<int>(8);
    Assert.Empty(buffer.ToArray());
  }

  [Fact]
  public void WrittenSpan_Empty_IsEmpty()
  {
    var buffer = new FixedSizeRingBuffer<int>(8);
    Assert.True(buffer.WrittenSpan.IsEmpty);
  }

  [Fact]
  public void WrittenSpan_Continuous()
  {
    var buffer = new FixedSizeRingBuffer<int>(8);
    buffer.AddLastRange([1, 2, 3, 4]);
    var span = buffer.WrittenSpan;
    Assert.False(span.IsEmpty);
    Assert.Equal(4, span.Length);
    Assert.Equal(1, span[0]);
    Assert.Equal(4, span[3]);
  }

  [Fact]
  public void WrittenSpan_Wrapped_AfterRemoveFirst()
  {
    var buffer = new FixedSizeRingBuffer<int>(8);
    buffer.AddLastRange([1, 2, 3, 4, 5, 6, 7, 8]);
    buffer.RemoveFirst(3);
    buffer.AddLastRange([9, 10, 11]);
    var span = buffer.WrittenSpan;
    var arr = span.ToArray();
    Assert.Equal([4, 5, 6, 7, 8, 9, 10, 11], arr);
  }

  [Fact]
  public void WrittenMemory_Continuous_SingleSegment()
  {
    var buffer = new FixedSizeRingBuffer<int>(8);
    buffer.AddLastRange([1, 2, 3, 4]);

    var memory = buffer.WrittenMemory;

    Assert.Equal(4, memory.Length);
    Assert.True(memory.Second.IsEmpty);
    Assert.Equal([1, 2, 3, 4], memory.First.ToArray());
  }

  [Fact]
  public void WrittenMemory_Wrapped_TwoSegments()
  {
    var buffer = new FixedSizeRingBuffer<int>(8);
    buffer.AddLastRange([1, 2, 3, 4, 5, 6, 7, 8]);
    buffer.RemoveFirst(3);          // Head 移到 3，剩 5 字节
    buffer.AddLastRange([9, 10, 11]); // 绕圈

    var memory = buffer.WrittenMemory;

    Assert.False(memory.Second.IsEmpty);
    Assert.Equal(8, memory.Length);
    Assert.Equal([4, 5, 6, 7, 8], memory.First.ToArray());
    Assert.Equal([9, 10, 11], memory.Second.ToArray());
  }

  [Fact]
  public void WrittenMemory_Empty_IsEmpty()
  {
    var buffer = new FixedSizeRingBuffer<int>(8);

    var memory = buffer.WrittenMemory;

    Assert.True(memory.IsEmpty);
    Assert.True(memory.First.IsEmpty);
    Assert.True(memory.Second.IsEmpty);
  }

  [Fact]
  public void RingBufferSpan_CopyTo()
  {
    var buffer = new FixedSizeRingBuffer<int>(8);
    buffer.AddLastRange([1, 2, 3]);
    var dest = new int[3];
    buffer.WrittenSpan.CopyTo(dest);
    Assert.Equal([1, 2, 3], dest);
  }

  [Fact]
  public void RingBufferSpan_CopyFrom()
  {
    var buffer = new FixedSizeRingBuffer<int>(8);
    buffer.AddLastRange([9, 9, 9]);
    var source = new[] { 1, 2, 3 };
    buffer.WrittenSpan.CopyFrom(source);
    Assert.Equal(1, buffer[0]);
    Assert.Equal(2, buffer[1]);
    Assert.Equal(3, buffer[2]);
  }

  [Fact]
  public void RingBufferSpan_Slice()
  {
    var buffer = new FixedSizeRingBuffer<int>(8);
    buffer.AddLastRange([10, 20, 30, 40]);
    var slice = buffer.WrittenSpan.Slice(1, 2);
    Assert.Equal(2, slice.Length);
    Assert.Equal(20, slice[0]);
    Assert.Equal(30, slice[1]);
  }

  [Fact]
  public void RingBufferSpan_Enumerator()
  {
    var buffer = new FixedSizeRingBuffer<int>(8);
    buffer.AddLastRange([1, 2, 3]);
    var results = new List<int>();
    var enumerator = buffer.WrittenSpan.GetEnumerator();
    while (enumerator.MoveNext())
    {
      results.Add(enumerator.Current);
    }

    Assert.Equal([1, 2, 3], results);
  }

  [Fact]
  public void Enumerator_IEnumerable()
  {
    var buffer = new FixedSizeRingBuffer<int>(8);
    buffer.AddLastRange([5, 6, 7]);
    var results = new List<int>();
    foreach (var val in buffer)
    {
      results.Add(val);
    }

    Assert.Equal([5, 6, 7], results);
  }

  // 容量上界。

  /// <summary>超过 2^30 的容量请求必须抛异常，而不是静默降级。</summary>
  /// <remarks><c>CalculateCapacity</c> 的「全 0 填充 + 1」在入参大于 2^30 时会溢出成负值，随后落入 <c>size &lt; 8</c> 分支使容量静默变成 8。</remarks>
  [Theory]
  [InlineData((1 << 30) + 1)] // 1,073,741,825 —— 溢出阈值
  [InlineData(int.MaxValue)]
  public void Constructor_CapacityAboveUpperBound_Throws(int capacity)
    => Assert.Throws<ArgumentOutOfRangeException>(() => new FixedSizeRingBuffer<byte>(capacity));
}
