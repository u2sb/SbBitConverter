using CommunityToolkit.Diagnostics;
using System.Collections.Generic;
using System;

namespace Sb.Extensions.System.Buffers;

/// <summary>环形缓冲的两段 Span 视图；同步解析/切片/拷贝优先使用，避免把 <see langword="ref struct" /> 带过 <c>await</c>。</summary>
/// <typeparam name="T">元素类型。</typeparam>
/// <remarks>视图是零拷贝窗口，只保证到下一次 Commit；覆盖绕回后旧视图不可继续读取，需要稳定数据时先复制。</remarks>
public readonly ref struct RingBufferSpan<T> where T : unmanaged
{
  /// <summary>第一个连续内存段。</summary>
  public Span<T> First { get; }

  /// <summary>第二个连续内存段。</summary>
  public Span<T> Second { get; }

  /// <summary>两段内存的总长度。</summary>
  public int Length { get; }

  /// <summary>两段内存的总长度（与 <see cref="Length" /> 相同）。</summary>
  public int Count => Length;

  /// <summary>是否为空。</summary>
  public bool IsEmpty => Length == 0;

  internal RingBufferSpan(Span<T> first, Span<T> second, int length)
  {
    First = first;
    Second = second;
    Length = length;
  }

  /// <summary>获取指定索引的元素引用。</summary>
  /// <param name="index">元素索引。</param>
  /// <returns>元素引用。</returns>
  /// <exception cref="ArgumentOutOfRangeException"><paramref name="index" /> 不在 [0, Length) 内。</exception>
  public ref T this[int index]
  {
    get
    {
      if (index < 0 || index >= Length)
      {
        throw new ArgumentOutOfRangeException(nameof(index));
      }

      if (index < First.Length)
      {
        return ref First[index];
      }

      return ref Second[index - First.Length];
    }
  }

  /// <summary>返回指定元素首次出现的索引；未找到返回 -1。</summary>
  /// <param name="item">要查找的元素。</param>
  /// <returns>首个匹配项的索引，未找到为 -1。</returns>
  public int IndexOf(T item)
  {
    for (var i = 0; i < Length; i++)
    {
      if (i < First.Length)
      {
        if (EqualityComparer<T>.Default.Equals(First[i], item))
        {
          return i;
        }
      }
      else
      {
        if (EqualityComparer<T>.Default.Equals(Second[i - First.Length], item))
        {
          return i;
        }
      }
    }

    return -1;
  }

  /// <summary>把当前视图的内容复制到 <paramref name="destination" />。</summary>
  /// <param name="destination">目标 Span。</param>
  /// <exception cref="ArgumentException"><paramref name="destination" /> 的长度小于 <see cref="Length" />。</exception>
  public void CopyTo(Span<T> destination)
  {
    if (destination.Length < Length)
    {
      ThrowHelper.ThrowArgumentException("Destination span is too short.", nameof(destination));
    }

    if (!First.IsEmpty)
    {
      First.CopyTo(destination);
    }

    if (!Second.IsEmpty)
    {
      Second.CopyTo(destination[First.Length..]);
    }
  }

  /// <summary>用 <paramref name="source" /> 覆写当前视图，源长度须不大于 <see cref="Length" />。</summary>
  /// <param name="source">源 Span。</param>
  /// <exception cref="ArgumentException"><paramref name="source" /> 的长度大于 <see cref="Length" />。</exception>
  public void CopyFrom(ReadOnlySpan<T> source)
  {
    if (source.Length > Length)
    {
      ThrowHelper.ThrowArgumentException("Source span is too long.", nameof(source));
    }

    if (First.Length >= source.Length)
    {
      source.CopyTo(First);
    }
    else
    {
      source[..First.Length].CopyTo(First);
      source.Slice(First.Length, source.Length - First.Length).CopyTo(Second);
    }
  }

  /// <summary>按元素顺序返回新数组（显式分配）。</summary>
  /// <returns>元素数组；视图为空时返回空数组。</returns>
  public T[] ToArray()
  {
    if (Length == 0)
    {
      return [];
    }

    var result = new T[Length];
    CopyTo(result);
    return result;
  }

  /// <summary>返回从 <paramref name="start" /> 到末尾的子视图。</summary>
  /// <param name="start">起始索引。</param>
  /// <returns>子视图；<paramref name="start" /> 越界抛 <see cref="ArgumentOutOfRangeException" />。</returns>
  public RingBufferSpan<T> Slice(int start)
  {
    var length = Length - start;
    return Slice(start, length);
  }

  /// <summary>返回从 <paramref name="start" /> 起、长 <paramref name="length" /> 的子视图。</summary>
  /// <param name="start">起始索引。</param>
  /// <param name="length">元素个数；越界抛 <see cref="ArgumentOutOfRangeException" />。</param>
  public RingBufferSpan<T> Slice(int start, int length)
  {
    if (start < 0 || length < 0 || start + length > Length)
    {
      throw new ArgumentOutOfRangeException();
    }

    if (start < First.Length)
    {
      var firstSliceLen = Math.Min(length, First.Length - start);
      var first = First.Slice(start, firstSliceLen);
      var second = length > firstSliceLen ? Second[..(length - firstSliceLen)] : Span<T>.Empty;
      return new RingBufferSpan<T>(first, second, length);
    }
    else
    {
      var secondStart = start - First.Length;
      var first = Second.Slice(secondStart, length);
      return new RingBufferSpan<T>(first, Span<T>.Empty, length);
    }
  }

  /// <summary>获取枚举器：先第一段再第二段，顺序与视图一致。</summary>
  /// <returns>枚举器。</returns>
  public Enumerator GetEnumerator() => new(this);

  /// <summary>初始化枚举器。</summary>
  /// <param name="span">要被枚举的视图。</param>
  public ref struct Enumerator(RingBufferSpan<T> span)
  {
    private Span<T>.Enumerator _firstEnumerator = span.First.GetEnumerator();
    private Span<T>.Enumerator _secondEnumerator = span.Second.GetEnumerator();
    private bool _useFirst = true;

    /// <summary>移动到下一个元素（先第一段，段尽后转第二段）。</summary>
    /// <returns>是否还有下一个元素。</returns>
    public bool MoveNext()
    {
      if (_useFirst)
      {
        if (_firstEnumerator.MoveNext())
        {
          return true;
        }

        _useFirst = false;
      }

      return _secondEnumerator.MoveNext();
    }

    /// <summary>
    ///   获取枚举器的当前元素。如果当前正在枚举第一个 Span，则返回第一个 Span 的当前元素；如果当前正在枚举第二个 Span，则返回第二个 Span 的当前元素。
    /// </summary>
    public T Current => _useFirst ? _firstEnumerator.Current : _secondEnumerator.Current;
  }
}

/// <summary>环形缓冲的两段只读内存视图；用于跨 <c>await</c>、事件参数或需要长期保存的场景。</summary>
/// <typeparam name="T">元素类型。</typeparam>
/// <remarks>视图仍是零拷贝窗口，不是快照；只保证到下一次 Commit，覆盖期间多字结构体可能撕裂，需要稳定数据时先复制。</remarks>
public readonly struct RingBufferMemory<T>
{
  /// <summary>第一个连续内存段。</summary>
  public ReadOnlyMemory<T> First { get; }

  /// <summary>第二个连续内存段（未绕圈时为空）。</summary>
  public ReadOnlyMemory<T> Second { get; }

  /// <summary>两段内存的总长度。</summary>
  public int Length { get; }

  /// <summary>是否为空。</summary>
  public bool IsEmpty => Length == 0;

  /// <summary>用两段连续内存创建只读视图，总长度为两段长度之和。</summary>
  /// <param name="first">第一段。</param>
  /// <param name="second">第二段；无第二段时传空。</param>
  public RingBufferMemory(ReadOnlyMemory<T> first, ReadOnlyMemory<T> second)
  {
    First = first;
    Second = second;
    Length = first.Length + second.Length;
  }

  /// <summary>用一段连续内存创建只读视图。</summary>
  /// <param name="first">唯一的内存段。</param>
  public RingBufferMemory(ReadOnlyMemory<T> first) : this(first, ReadOnlyMemory<T>.Empty)
  {
  }

  /// <summary>返回从 <paramref name="start" /> 起、长 <paramref name="length" /> 的子视图。</summary>
  /// <param name="start">起始索引。</param>
  /// <param name="length">元素个数。</param>
  /// <returns>跨段时按原两段切分，不复制数据。</returns>
  /// <exception cref="ArgumentOutOfRangeException">越界。</exception>
  public RingBufferMemory<T> Slice(int start, int length)
  {
    if (start < 0 || length < 0 || start > Length - length)
    {
      throw new ArgumentOutOfRangeException(nameof(start));
    }

    if (start >= First.Length)
    {
      return new RingBufferMemory<T>(
        Second.Slice(start - First.Length, length), ReadOnlyMemory<T>.Empty, length);
    }

    var firstLength = Math.Min(length, First.Length - start);
    var first = First.Slice(start, firstLength);
    var secondLength = length - firstLength;
    var second = secondLength == 0 ? ReadOnlyMemory<T>.Empty : Second.Slice(0, secondLength);
    return new RingBufferMemory<T>(first, second, length);
  }

  internal RingBufferMemory(ReadOnlyMemory<T> first, ReadOnlyMemory<T> second, int length)
  {
    First = first;
    Second = second;
    Length = length;
  }
}

/// <summary>Peek 时的 Head 快照，作为 <see cref="SpscRingBuffer{T}.Advance(in RingBufferPosition, int)" /> 的基准；调用方不应解释其值。</summary>
public readonly struct RingBufferPosition
{
  internal RingBufferPosition(long head)
  {
    Head = head;
  }

  /// <summary>逻辑 Head（32 位序号）；调用方只用于诊断或转发，不应自行解释推进规则。</summary>
  public long Head { get; }
}
