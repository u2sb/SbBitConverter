using Sb.Extensions.System.Buffers;
using Xunit;

namespace SbBitConverter.Tests.Tests;

/// <summary>并发包装层：覆盖计数透出与锁内数组快照枚举。</summary>
public class ConcurrentRingBufferLayerTests
{
  [Fact]
  public void OverwrittenCount_IsExposed()
  {
    var buffer = new ConcurrentFixedSizeRingBuffer<int>(8);

    for (var i = 0; i < 12; i++)
    {
      buffer.AddLast(i);
    }

    Assert.Equal(4, buffer.OverwrittenCount);
    Assert.Equal(8, buffer.Count);
  }

  [Fact]
  public void Enumerator_UsesSnapshot_UnaffectedByLaterWrites()
  {
    var buffer = new ConcurrentFixedSizeRingBuffer<int>(8);
    buffer.AddLastRange([1, 2, 3]);

    using var enumerator = buffer.GetEnumerator();
    Assert.True(enumerator.MoveNext());
    Assert.Equal(1, enumerator.Current);

    // 枚举已取快照：后续写入不改变本轮结果
    buffer.AddLast(4);

    var rest = new List<int> { enumerator.Current };
    while (enumerator.MoveNext())
    {
      rest.Add(enumerator.Current);
    }

    Assert.Equal([1, 2, 3], rest);
    Assert.Equal(4, buffer.Count);
  }

  [Fact]
  public void WrittenSpan_WorksThroughFacade()
  {
    var buffer = new ConcurrentFixedSizeRingBuffer<int>(8);
    buffer.AddLastRange([5, 6, 7]);

    var span = buffer.WrittenSpan;

    Assert.Equal(3, span.Length);
    Assert.Equal([5, 6, 7], span.ToArray());
  }
}
