using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;

namespace Sb.Extensions.System.Buffers;

/// <summary><see cref="FixedSizeRingBuffer{T}" /> 的线程安全包装，使用 <see cref="SpinLock" /> 保护读写。</summary>
/// <remarks>
///   返回 <c>ref</c> / <c>Span</c> / 迭代器的入口只在锁内保证一致性，锁释放后值可能被并发覆盖；需要稳定副本时用 <see cref="GetCopy" /> / <see cref="ToArray" />。
/// </remarks>
public sealed class ConcurrentFixedSizeRingBuffer<T> : IReadOnlyList<T> where T : unmanaged
{
  private readonly FixedSizeRingBuffer<T> _inner;
  private SpinLock _lock = new(false);

  /// <inheritdoc cref="FixedSizeRingBuffer{T}(int)" />
  public ConcurrentFixedSizeRingBuffer(int capacity = 1024)
  {
    _inner = new FixedSizeRingBuffer<T>(capacity);
  }

  /// <inheritdoc cref="FixedSizeRingBuffer{T}.Capacity" />
  public int Capacity => _inner.Capacity;

  /// <inheritdoc cref="FixedSizeRingBuffer{T}.IsEmpty" />
  public bool IsEmpty
  {
    get
    {
      var lockTaken = false;
      _lock.Enter(ref lockTaken);
      try
      {
        return _inner.IsEmpty;
      }
      finally
      {
        if (lockTaken)
        {
          _lock.Exit();
        }
      }
    }
  }

  /// <inheritdoc cref="FixedSizeRingBuffer{T}.IsFull" />
  public bool IsFull
  {
    get
    {
      var lockTaken = false;
      _lock.Enter(ref lockTaken);
      try
      {
        return _inner.IsFull;
      }
      finally
      {
        if (lockTaken)
        {
          _lock.Exit();
        }
      }
    }
  }

  /// <summary>累计被覆盖（写满后淘汰）的元素数；底层为原子读，无需持锁。</summary>
  public long OverwrittenCount => _inner.OverwrittenCount;

  /// <summary>获取已写入数据的 Span 视图；底层缓冲构造后永不重分配，但锁释放后数据可能被并发覆盖。</summary>
  /// <remarks>需要稳定副本时请用 <see cref="ToArray" />。</remarks>
  public RingBufferSpan<T> WrittenSpan
  {
    get
    {
      var lockTaken = false;
      _lock.Enter(ref lockTaken);
      try
      {
        return _inner.WrittenSpan;
      }
      finally
      {
        if (lockTaken)
        {
          _lock.Exit();
        }
      }
    }
  }

  /// <summary>获取指定索引元素的引用。</summary>
  /// <remarks><paramref name="index" /> 为逻辑索引（0 为最旧元素），越界抛 <see cref="ArgumentOutOfRangeException" />；引用指向的数组永不重分配，但元素值可能被并发覆盖，需一致副本时用 <see cref="GetCopy" />。</remarks>
  public ref T this[int index]
  {
    get
    {
      var lockTaken = false;
      _lock.Enter(ref lockTaken);
      try
      {
        return ref _inner[index];
      }
      finally
      {
        if (lockTaken)
        {
          _lock.Exit();
        }
      }
    }
  }

  /// <summary>在锁内复制指定索引的元素并返回独立副本，不受并发写入影响。</summary>
  /// <remarks><paramref name="index" /> 为逻辑索引（0 为最旧元素），越界抛 <see cref="ArgumentOutOfRangeException" />；读取一致快照应使用 <see cref="ToArray" />。</remarks>
  public T GetCopy(int index)
  {
    var lockTaken = false;
    _lock.Enter(ref lockTaken);
    try
    {
      return _inner[index];
    }
    finally
    {
      if (lockTaken)
      {
        _lock.Exit();
      }
    }
  }

  /// <inheritdoc cref="FixedSizeRingBuffer{T}.Count" />
  public int Count
  {
    get
    {
      var lockTaken = false;
      _lock.Enter(ref lockTaken);
      try
      {
        return _inner.Count;
      }
      finally
      {
        if (lockTaken)
        {
          _lock.Exit();
        }
      }
    }
  }

  T IReadOnlyList<T>.this[int index] => this[index];

  /// <summary>枚举已写入元素：锁内取数组快照，锁外遍历快照，不受后续并发写入影响。</summary>
  public IEnumerator<T> GetEnumerator()
  {
    T[] snapshot;
    var lockTaken = false;
    _lock.Enter(ref lockTaken);
    try
    {
      snapshot = _inner.ToArray();
    }
    finally
    {
      if (lockTaken)
      {
        _lock.Exit();
      }
    }

    foreach (var item in snapshot)
    {
      yield return item;
    }
  }

  IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

  #region 快照

  /// <inheritdoc cref="FixedSizeRingBuffer{T}.ToArray" />
  public T[] ToArray()
  {
    var lockTaken = false;
    _lock.Enter(ref lockTaken);
    try
    {
      return _inner.ToArray();
    }
    finally
    {
      if (lockTaken)
      {
        _lock.Exit();
      }
    }
  }

  #endregion

  #region 写操作

  /// <inheritdoc cref="FixedSizeRingBuffer{T}.AddLast(T)" />
  public void AddLast(T item)
  {
    var lockTaken = false;
    _lock.Enter(ref lockTaken);
    try
    {
      _inner.AddLast(item);
    }
    finally
    {
      if (lockTaken)
      {
        _lock.Exit();
      }
    }
  }

  /// <inheritdoc cref="FixedSizeRingBuffer{T}.AddLastRange" />
  public void AddLastRange(ReadOnlySpan<T> items)
  {
    // 空入参直接返回，无需进入临界区。
    if (items.IsEmpty)
    {
      return;
    }

    var lockTaken = false;
    _lock.Enter(ref lockTaken);
    try
    {
      _inner.AddLastRange(items);
    }
    finally
    {
      if (lockTaken)
      {
        _lock.Exit();
      }
    }
  }

  /// <inheritdoc cref="FixedSizeRingBuffer{T}.AddFirst(T)" />
  public void AddFirst(T item)
  {
    var lockTaken = false;
    _lock.Enter(ref lockTaken);
    try
    {
      _inner.AddFirst(item);
    }
    finally
    {
      if (lockTaken)
      {
        _lock.Exit();
      }
    }
  }

  /// <inheritdoc cref="FixedSizeRingBuffer{T}.Clear" />
  public void Clear()
  {
    var lockTaken = false;
    _lock.Enter(ref lockTaken);
    try
    {
      _inner.Clear();
    }
    finally
    {
      if (lockTaken)
      {
        _lock.Exit();
      }
    }
  }

  #endregion

  #region 移除操作

  /// <inheritdoc cref="FixedSizeRingBuffer{T}.RemoveFirst()" />
  public T RemoveFirst()
  {
    var lockTaken = false;
    _lock.Enter(ref lockTaken);
    try
    {
      return _inner.RemoveFirst();
    }
    finally
    {
      if (lockTaken)
      {
        _lock.Exit();
      }
    }
  }

  /// <inheritdoc cref="FixedSizeRingBuffer{T}.RemoveFirst(int)" />
  public void RemoveFirst(int n)
  {
    var lockTaken = false;
    _lock.Enter(ref lockTaken);
    try
    {
      _inner.RemoveFirst(n);
    }
    finally
    {
      if (lockTaken)
      {
        _lock.Exit();
      }
    }
  }

  /// <inheritdoc cref="FixedSizeRingBuffer{T}.RemoveLast()" />
  public T RemoveLast()
  {
    var lockTaken = false;
    _lock.Enter(ref lockTaken);
    try
    {
      return _inner.RemoveLast();
    }
    finally
    {
      if (lockTaken)
      {
        _lock.Exit();
      }
    }
  }

  /// <inheritdoc cref="FixedSizeRingBuffer{T}.RemoveLast(int)" />
  public void RemoveLast(int n)
  {
    var lockTaken = false;
    _lock.Enter(ref lockTaken);
    try
    {
      _inner.RemoveLast(n);
    }
    finally
    {
      if (lockTaken)
      {
        _lock.Exit();
      }
    }
  }

  #endregion

  #region 查找

  /// <inheritdoc cref="FixedSizeRingBuffer{T}.IndexOf(T)" />
  public int IndexOf(T item)
  {
    var lockTaken = false;
    _lock.Enter(ref lockTaken);
    try
    {
      return _inner.IndexOf(item);
    }
    finally
    {
      if (lockTaken)
      {
        _lock.Exit();
      }
    }
  }

  /// <inheritdoc cref="FixedSizeRingBuffer{T}.Contains(T)" />
  public bool Contains(T item) => IndexOf(item) >= 0;

  #endregion
}
