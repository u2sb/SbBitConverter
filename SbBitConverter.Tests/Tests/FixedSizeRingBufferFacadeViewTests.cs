using System.Buffers;
using Sb.Extensions.System.Buffers;
using Xunit;

namespace SbBitConverter.Tests.Tests;

/// <summary>门面视图与覆盖计数：WrittenSpan/WrittenMemory 映射核心 Peek，Clear/满环/双端操作保持列表语义。</summary>
public class FixedSizeRingBufferFacadeViewTests
{
  [Fact]
  public void WrittenSpan_And_WrittenMemory_SameContent_Wrapped()
  {
    var buffer = new FixedSizeRingBuffer<int>(8);
    buffer.AddLastRange([1, 2, 3, 4, 5, 6, 7, 8]);
    buffer.RemoveFirst(3);
    buffer.AddLastRange([9, 10, 11]);

    var span = buffer.WrittenSpan;
    var memory = buffer.WrittenMemory;

    Assert.Equal(8, span.Length);
    Assert.Equal(8, memory.Length);
    Assert.Equal(span.ToArray(), RingViewTestHelpers.ToArray(memory));
    Assert.Equal([4, 5, 6, 7, 8], memory.First.ToArray());
    Assert.Equal([9, 10, 11], memory.Second.ToArray());
  }

  [Fact]
  public void WrittenSpan_Empty_AfterClear()
  {
    var buffer = new FixedSizeRingBuffer<int>(8);
    buffer.AddLastRange([1, 2, 3]);

    buffer.Clear();

    Assert.True(buffer.WrittenSpan.IsEmpty);
    Assert.True(buffer.WrittenMemory.IsEmpty);
    Assert.Empty(buffer);
  }

  [Fact]
  public void OverwrittenCount_TracksOverwrite()
  {
    var buffer = new FixedSizeRingBuffer<int>(8);

    for (var i = 0; i < 12; i++)
    {
      buffer.AddLast(i);
    }

    Assert.Equal(8, buffer.Count);
    Assert.Equal(4, buffer.OverwrittenCount);
    Assert.Equal([4, 5, 6, 7, 8, 9, 10, 11], buffer.ToArray());
  }

  [Fact]
  public void Clear_ThenAddLast_KeepsNewData()
  {
    var buffer = new FixedSizeRingBuffer<int>(8);
    buffer.AddLastRange([1, 2, 3]);

    buffer.Clear();
    buffer.AddLastRange([7, 8]);

    Assert.Equal(2, buffer.Count);
    Assert.Equal([7, 8], buffer.ToArray());
    Assert.Equal(0, buffer.OverwrittenCount);
  }

  [Fact]
  public void DoubleEndedOperations_KeepLogicalOrder()
  {
    var buffer = new FixedSizeRingBuffer<int>(8);
    buffer.AddLastRange([1, 2, 3]);

    buffer.AddFirst(0);
    var last = buffer.RemoveLast();

    Assert.Equal(3, last);
    Assert.Equal([0, 1, 2], buffer.ToArray());
    Assert.Equal(0, buffer.GetCopy(0));
    Assert.Equal(2, buffer.GetCopy(2));
    Assert.Equal(-1, buffer.IndexOf(99));
    Assert.Equal(1, buffer.IndexOf(1));
  }

  [Fact]
  public void WrittenMemory_UsableForSequenceConversion()
  {
    var buffer = new FixedSizeRingBuffer<byte>(8);
    buffer.AddLastRange("abcd"u8);

    var sequence = buffer.WrittenMemory.ToReadOnlySequence(buffer.Count);

    Assert.Equal("abcd"u8.ToArray(), sequence.ToArray());
  }
}
