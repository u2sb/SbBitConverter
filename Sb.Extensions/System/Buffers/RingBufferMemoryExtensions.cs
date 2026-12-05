using System;
using System.Buffers;

namespace Sb.Extensions.System.Buffers;

/// <summary>
///   <see cref="RingBufferMemory{T}" /> 的序列转换辅助：把两段只读内存按长度拼成
///   <see cref="ReadOnlySequence{T}" />（零拷贝；调用方须持有缓冲区锁）。
/// </summary>
public static class RingBufferMemoryExtensions
{
  /// <summary>取前 <paramref name="length" /> 个元素构造只读序列；未绕圈时为单段，绕圈时最多两段。</summary>
  /// <param name="memory">环形缓冲的只读内存视图。</param>
  /// <param name="length">需要的元素个数（与 <see cref="RingBufferMemory{T}.Length" /> 同单位，非字节数）；超过视图长度时截断。</param>
  public static ReadOnlySequence<T> ToReadOnlySequence<T>(this in RingBufferMemory<T> memory, int length)
  {
    if (length <= 0 || memory.IsEmpty)
    {
      return ReadOnlySequence<T>.Empty;
    }

    var first = memory.First.Length <= length ? memory.First : memory.First[..length];
    if (first.Length >= length)
    {
      return new ReadOnlySequence<T>(first);
    }

    var secondLength = Math.Min(memory.Second.Length, length - first.Length);
    if (secondLength <= 0)
    {
      return new ReadOnlySequence<T>(first);
    }

    var second = memory.Second[..secondLength];
    var firstSegment = new Segment<T>(first, 0);
    var lastSegment = firstSegment.Append(second);
    return new ReadOnlySequence<T>(firstSegment, 0, lastSegment, secondLength);
  }

  private sealed class Segment<T> : ReadOnlySequenceSegment<T>
  {
    internal Segment(ReadOnlyMemory<T> memory, long runningIndex)
    {
      Memory = memory;
      RunningIndex = runningIndex;
    }

    internal Segment<T> Append(ReadOnlyMemory<T> memory)
    {
      var next = new Segment<T>(memory, RunningIndex + Memory.Length);
      Next = next;
      return next;
    }
  }
}
