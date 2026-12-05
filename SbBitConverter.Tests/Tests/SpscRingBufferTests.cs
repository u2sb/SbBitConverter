using System.Reflection;
using Sb.Extensions.System.Buffers;
using Xunit;

namespace SbBitConverter.Tests.Tests;

/// <summary><see cref="SpscRingBuffer{T}" /> 核心：写段/提交、Span/Memory 视图、Advance 快照语义、Clear、32 位回绕与并发单写单读。</summary>
public class SpscRingBufferTests
{
  [Fact]
  public void Constructor_RoundsCapacity_AndValidates()
  {
    Assert.Equal(8, new SpscRingBuffer<int>(1).Capacity);
    Assert.Equal(8, new SpscRingBuffer<int>(8).Capacity);
    Assert.Equal(16, new SpscRingBuffer<int>(9).Capacity);
    Assert.Equal(1024, new SpscRingBuffer<int>().Capacity);

    Assert.Throws<ArgumentOutOfRangeException>(() => new SpscRingBuffer<int>(0));
    Assert.Throws<ArgumentOutOfRangeException>(() => new SpscRingBuffer<int>(-1));
    Assert.Throws<ArgumentOutOfRangeException>(() => new SpscRingBuffer<byte>((1 << 30) + 1));
  }

  [Fact]
  public void Add_ThenPeekSpan_ThenAdvance()
  {
    var ring = new SpscRingBuffer<int>(16);
    ring.Add(10);
    ring.Add(20);
    ring.Add(30);

    Assert.Equal(3, ring.Count);
    Assert.False(ring.IsEmpty);

    var view = ring.PeekSpan(16, out var position);
    Assert.Equal(3, view.Length);
    Assert.Equal([10, 20, 30], view.ToArray());
    Assert.Equal(3, ring.Count);

    ring.Advance(position, 2);

    var memory = ring.PeekMemory(16, out _);
    Assert.Equal(1, memory.Length);
    Assert.Equal([30], RingViewTestHelpers.ToArray(memory));
  }

  [Fact]
  public void TryPeek_Empty_ReturnsFalse_Peek_Empty_Throws()
  {
    var ring = new SpscRingBuffer<int>(8);

    Assert.False(ring.TryPeekSpan(4, out var span, out _));
    Assert.True(span.IsEmpty);
    Assert.False(ring.TryPeekMemory(4, out var memory, out _));
    Assert.True(memory.IsEmpty);

    Assert.Throws<InvalidOperationException>(() => ring.PeekSpan(4, out _));
    Assert.Throws<InvalidOperationException>(() => ring.PeekMemory(4, out _));
    Assert.Throws<InvalidOperationException>(() => ring.Advance(default, 1));
  }

  [Fact]
  public void GetWriteSpan_StopsAtArrayEnd_AndCommitPublishes()
  {
    var ring = new SpscRingBuffer<byte>(8);
    ring.Write("abcde"u8);

    var span = ring.GetWriteSpan(8);
    Assert.Equal(3, span.Length);
    "fgh"u8.CopyTo(span);
    ring.Commit(3);

    Assert.Equal("abcdefgh"u8.ToArray(), RingViewTestHelpers.ToArray(ring.PeekSpan(8, out _)));

    // Tail 已回到数组起点：下一次写段可以给满容量
    Assert.Equal(8, ring.GetWriteSpan(8).Length);
  }

  [Fact]
  public void Commit_ValidatesArguments()
  {
    var ring = new SpscRingBuffer<int>(8);

    Assert.Throws<ArgumentOutOfRangeException>(() => ring.Commit(-1));
    Assert.Throws<InvalidOperationException>(() => ring.Commit(1));

    var span = ring.GetWriteSpan(4);
    span[0] = 7;

    Assert.Throws<ArgumentOutOfRangeException>(() => ring.Commit(5));
    ring.Commit(1);

    Assert.Equal(1, ring.Count);
    Assert.Equal(7, ring.PeekSpan(1, out _)[0]);

    // 无待提交写段时 Commit(0) 是合法空操作
    ring.Commit(0);
    Assert.Equal(1, ring.Count);
  }

  [Fact]
  public void Write_LargerThanCapacity_KeepsLastAndCountsOverwritten()
  {
    var ring = new SpscRingBuffer<int>(8);
    var data = Enumerable.Range(0, 20).ToArray();

    ring.Write(data);

    Assert.Equal(8, ring.Count);
    Assert.Equal(12, ring.OverwrittenCount);
    Assert.Equal(data[^8..], RingViewTestHelpers.ToArray(ring.PeekSpan(8, out _)));
  }

  [Fact]
  public void PeekSpan_And_PeekMemory_ProduceSameView_AcrossSegments()
  {
    var ring = new SpscRingBuffer<int>(8);
    ring.Write([0, 1, 2, 3, 4, 5]);
    _ = ring.PeekSpan(6, out var firstPosition);
    ring.Advance(firstPosition, 6);
    ring.Write([6, 7, 8, 9]);

    var span = ring.PeekSpan(8, out var spanPosition);
    var memory = ring.PeekMemory(8, out _);

    Assert.Equal(4, span.Length);
    Assert.Equal(span.Length, memory.Length);
    Assert.Equal(2, span.First.Length);
    Assert.Equal(2, span.Second.Length);
    Assert.Equal(2, memory.First.Length);
    Assert.Equal(2, memory.Second.Length);
    Assert.Equal(span.ToArray(), RingViewTestHelpers.ToArray(memory));
    Assert.Equal([6, 7], span.First.ToArray());
    Assert.Equal([8, 9], span.Second.ToArray());

    ring.Advance(spanPosition, 4);

    Assert.Equal(0, ring.Count);
  }

  [Fact]
  public void Peek_ThenOverwrite_Advance_DoesNotSwallowUnseenData()
  {
    var ring = new SpscRingBuffer<int>(8);
    ring.Write([0, 1, 2, 3, 4, 5, 6, 7]);

    var peeked = ring.PeekSpan(4, out var position);
    Assert.Equal([0, 1, 2, 3], peeked.ToArray());

    // 写者再写 4 个：Tail 8→12、Head 0→4，覆盖读者看过的 0..3
    ring.Write([100, 101, 102, 103]);
    Assert.Equal(8, ring.Count);

    // 以 Peek 时的 Head=0 计算 target=4；当前 Head 已到 4，不能再从新 Head 吞掉 4..8
    ring.Advance(position, 4);

    Assert.Equal(8, ring.Count);
    var next = ring.PeekSpan(4, out _);
    Assert.Equal([4, 5, 6, 7], next.ToArray());
  }

  [Fact]
  public void Advance_ClampsToCurrentTail()
  {
    var ring = new SpscRingBuffer<int>(8);
    ring.Write([1, 2, 3]);

    var view = ring.PeekSpan(2, out var position);
    Assert.Equal(2, view.Length);

    ring.Advance(position, 100);

    Assert.Equal(0, ring.Count);
  }

  [Fact]
  public void Clear_KeepsInFlightWriteSegment()
  {
    var ring = new SpscRingBuffer<int>(8);
    ring.Write([1, 2, 3]);

    var span = ring.GetWriteSpan(4);
    span[0] = 9;
    span[1] = 10;

    ring.Clear();
    Assert.Equal(0, ring.Count);

    // Clear 只推进 Head，不重置 Tail，也不失效在飞写段
    ring.Commit(2);

    Assert.Equal(2, ring.Count);
    Assert.Equal([9, 10], RingViewTestHelpers.ToArray(ring.PeekSpan(8, out _)));
  }

  [Fact]
  public void Clear_ThenWritesAreVisible()
  {
    var ring = new SpscRingBuffer<int>(8);
    ring.Write([1, 2, 3]);
    ring.Clear();
    ring.Write([7, 8]);

    Assert.Equal(2, ring.Count);
    Assert.Equal([7, 8], RingViewTestHelpers.ToArray(ring.PeekSpan(8, out _)));
    Assert.Equal(0, ring.OverwrittenCount);
  }

  [Fact]
  public void LogicalPositions_WrapAt32Bits()
  {
    var ring = new SpscRingBuffer<byte>(8);
    RingViewTestHelpers.SetState(ring, head: 0xFFFF_FFFC, tail: 0xFFFF_FFFE);

    // 已有 2 字节；再写 6 字节后 Tail 回绕到 0x0000_0004
    ring.Write("abcd"u8);
    ring.Write("ef"u8);

    Assert.Equal(8, ring.Count);
    Assert.Equal(0, ring.OverwrittenCount);

    var view = ring.PeekSpan(8, out var position);
    Assert.Equal(4, view.First.Length);
    Assert.Equal(4, view.Second.Length);

    ring.Advance(position, 8);

    Assert.Equal(0, ring.Count);
  }

  [Fact]
  public async Task Concurrent_WriteAndRead_NoOverwrite_PreservesOrder()
  {
    const int total = 3000;
    var ring = new SpscRingBuffer<int>(4096);

    var producer = Task.Run(() =>
    {
      for (var i = 0; i < total; i++)
      {
        ring.Add(i);
      }
    });

    var received = new List<int>(total);
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));

    while (received.Count < total)
    {
      timeout.Token.ThrowIfCancellationRequested();

      if (ring.TryPeekMemory(256, out var view, out var position))
      {
        var data = RingViewTestHelpers.ToArray(view);
        ring.Advance(position, data.Length);
        received.AddRange(data);
      }
      else
      {
        await Task.Yield();
      }
    }

    await producer.WaitAsync(TimeSpan.FromSeconds(30));

    Assert.Equal(total, received.Count);
    for (var i = 0; i < total; i++)
    {
      Assert.Equal(i, received[i]);
    }

    Assert.Equal(0, ring.OverwrittenCount);
  }

  [Fact]
  public async Task Concurrent_WriteAndRead_WithOverwrite_StaysValid()
  {
    const int total = 200_000;
    var ring = new SpscRingBuffer<int>(64);

    var producer = Task.Run(() =>
    {
      for (var i = 0; i < total; i++)
      {
        ring.Add(i);
      }
    });

    var consumer = Task.Run(async () =>
    {
      var consumed = 0;
      using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));

      while (true)
      {
        timeout.Token.ThrowIfCancellationRequested();

        if (ring.TryPeekMemory(16, out var view, out var position))
        {
          var data = RingViewTestHelpers.ToArray(view);
          ring.Advance(position, data.Length);
          consumed += data.Length;

          foreach (var value in data)
          {
            Assert.InRange(value, 0, total - 1);
          }

          continue;
        }

        if (producer.IsCompleted && ring.Count == 0)
        {
          break;
        }

        await Task.Yield();
      }

      return consumed;
    });

    var consumedTotal = await consumer.WaitAsync(TimeSpan.FromSeconds(60));
    await producer.WaitAsync(TimeSpan.FromSeconds(60));

    Assert.True(consumedTotal > 0);
    Assert.True(ring.OverwrittenCount > 0);
  }
}

/// <summary>环视图测试辅助。</summary>
internal static class RingViewTestHelpers
{
  internal static T[] ToArray<T>(in RingBufferMemory<T> memory)
  {
    if (memory.IsEmpty)
    {
      return [];
    }

    var result = new T[memory.Length];
    memory.First.Span.CopyTo(result);
    memory.Second.Span.CopyTo(result.AsSpan(memory.First.Length));
    return result;
  }

  internal static T[] ToArray<T>(RingBufferSpan<T> span) where T : unmanaged => span.ToArray();

  /// <summary>通过反射预置核心逻辑位置，验证 32 位回绕。</summary>
  internal static void SetState<T>(SpscRingBuffer<T> ring, uint head, uint tail) where T : unmanaged
  {
    var field = typeof(SpscRingBuffer<T>).GetField("_state", BindingFlags.Instance | BindingFlags.NonPublic)
      ?? throw new InvalidOperationException("SpscRingBuffer._state 字段不存在，测试需要同步更新。");

    field.SetValue(ring, (long)(((ulong)tail << 32) | head));
  }
}
