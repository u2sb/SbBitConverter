using CommunityToolkit.Diagnostics;
using System;
using System.Buffers;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Sb.Extensions.System.Buffers;

/// <summary>固定大小的环形缓冲区：线程不安全的列表式门面，内部组合 <see cref="SpscRingBuffer{T}" />。</summary>
/// <typeparam name="T">元素类型（须为 unmanaged）。</typeparam>
/// <remarks>
///   <para>写满后覆盖最旧元素；<see cref="AddLast" /> / <see cref="AddLastRange" /> / <see cref="RemoveFirst()" /> 与视图读取在单线程下等价于原来的列表语义。</para>
///   <para>
///     列表式入口（索引器、枚举、<see cref="AddFirst" />、<see cref="RemoveLast()" />、<see cref="IndexOf" />、<see cref="Contains" />、
///     <see cref="ToArray" />）不是线程安全的，需要外部同步或使用 <see cref="ConcurrentFixedSizeRingBuffer{T}" /> 包装。
///   </para>
///   <para>
///     <see cref="WrittenSpan" /> / <see cref="WrittenMemory" /> 是底层核心的 Peek 视图，只保证到下一次写入提交；
///     <typeparamref name="T" /> 为多字结构体时，覆盖期间可能读到撕裂值，需要稳定数据请先复制。
///   </para>
/// </remarks>
public class FixedSizeRingBuffer<T> : IReadOnlyList<T> where T : unmanaged
{
  /// <summary>数组长度上限（<c>Array.MaxLength</c> 的兼容常量，ns2.0 无 BCL 版本）。</summary>
  private const int ArrayMaxLength = 0x7FFFFFC7;

  private readonly SpscRingBuffer<T> _core;

  /// <summary>创建环形缓冲区。</summary>
  /// <param name="capacity">容量：向上取整到 2 的幂，最小 8。</param>
  /// <exception cref="ArgumentOutOfRangeException"><paramref name="capacity" /> 不大于 0，或超过 2^30。</exception>
  public FixedSizeRingBuffer(int capacity = 1024)
  {
    _core = new SpscRingBuffer<T>(capacity);
  }

  /// <summary>
  ///   可以存储的最大元素数量
  /// </summary>
  public int Capacity => _core.Capacity;

  /// <summary>
  ///   是否为空
  /// </summary>
  public bool IsEmpty => _core.IsEmpty;

  /// <summary>
  ///   是否已满
  /// </summary>
  public bool IsFull => _core.IsFull;

  /// <summary>当前可读元素数量。</summary>
  public int Count => _core.Count;

  /// <summary>累计被覆盖（写满后淘汰）的元素数。</summary>
  public long OverwrittenCount => _core.OverwrittenCount;

  /// <summary>获取缓冲区的枚举器。</summary>
  /// <remarks>枚举开始时取一次 Count 快照；不是线程安全的，并发写入请用 <see cref="ConcurrentFixedSizeRingBuffer{T}" />。</remarks>
  public IEnumerator<T> GetEnumerator()
  {
    var count = Count;
    for (var i = 0; i < count; i++)
    {
      yield return _core.GetRef(i);
    }
  }

  IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

  #region 写端

  /// <summary>
  ///   在末尾添加单个元素；写满时覆盖最旧元素。
  /// </summary>
  /// <param name="item">待写入元素。</param>
  public void AddLast(T item) => _core.Add(item);

  /// <summary>
  ///   在末尾添加多个元素；写满时覆盖最旧元素，输入超过容量时只保留最新部分。
  /// </summary>
  /// <param name="items">待写入元素。</param>
  public void AddLastRange(ReadOnlySpan<T> items) => _core.Write(items);

  /// <summary>
  ///   在开头添加单个元素；已满时丢弃原末尾元素。
  /// </summary>
  /// <remarks>需外部同步（或使用 <see cref="ConcurrentFixedSizeRingBuffer{T}" /> 包装）：会回退 Head（必要时回退 Tail）。</remarks>
  public void AddFirst(T item) => _core.AddFirst(item);

  #endregion

  #region 移除

  /// <summary>
  ///   移除并返回开头的元素。
  /// </summary>
  /// <returns>被移除的元素。</returns>
  /// <exception cref="InvalidOperationException">缓冲区为空。</exception>
  public T RemoveFirst() => _core.RemoveFirst();

  /// <summary>
  ///   移除开头的 <paramref name="n" /> 个元素。
  /// </summary>
  /// <param name="n">元素个数；须在 [0, Count] 内。</param>
  /// <exception cref="ArgumentOutOfRangeException"><paramref name="n" /> 为负或超过 <see cref="Count" />。</exception>
  public void RemoveFirst(int n) => _core.RemoveFirst(n);

  /// <summary>
  ///   移除并返回末尾的元素。
  /// </summary>
  /// <remarks>需外部同步（或使用 <see cref="ConcurrentFixedSizeRingBuffer{T}" /> 包装）：会回退 Tail。</remarks>
  /// <returns>被移除的元素。</returns>
  /// <exception cref="InvalidOperationException">缓冲区为空。</exception>
  public T RemoveLast() => _core.RemoveLast();

  /// <summary>
  ///   移除末尾的 <paramref name="n" /> 个元素。
  /// </summary>
  /// <param name="n">元素个数；须在 [0, Count] 内。</param>
  /// <remarks>需外部同步（或使用 <see cref="ConcurrentFixedSizeRingBuffer{T}" /> 包装）。</remarks>
  /// <exception cref="ArgumentOutOfRangeException"><paramref name="n" /> 为负或超过 <see cref="Count" />。</exception>
  public void RemoveLast(int n) => _core.RemoveLast(n);

  #endregion

  #region 视图

  /// <summary>获取已写入数据的只读内存视图（两段；未绕圈时 <see cref="RingBufferMemory{T}.Second" /> 为空）。</summary>
  /// <remarks>映射核心的 Peek 视图，不推进 Head；只保证到下一次写入提交，需要稳定数据请复制。</remarks>
  public RingBufferMemory<T> WrittenMemory
  {
    get
    {
      _ = _core.TryPeekMemory(_core.Capacity, out var view, out _);
      return view;
    }
  }

  /// <summary>获取已写入数据的 Span 视图（两段；未绕圈时 <see cref="RingBufferSpan{T}.Second" /> 为空）。</summary>
  /// <remarks>映射核心的 Peek 视图，不推进 Head；只保证到下一次写入提交，需要稳定数据请复制。</remarks>
  public RingBufferSpan<T> WrittenSpan
  {
    get
    {
      _ = _core.TryPeekSpan(_core.Capacity, out var view, out _);
      return view;
    }
  }

  #endregion

  #region 列表访问

  /// <summary>
  ///   获取指定索引的元素引用（0 为最旧元素）。
  /// </summary>
  /// <remarks>需外部同步（或使用 <see cref="ConcurrentFixedSizeRingBuffer{T}" /> 包装）；引用指向的数据可能被并发覆盖。</remarks>
  public ref T this[int index] => ref _core.GetRef(index);

  T IReadOnlyList<T>.this[int index] => this[index];

  /// <summary>复制指定索引的元素（0 为最旧元素）。</summary>
  /// <param name="index">逻辑索引。</param>
  /// <returns>元素副本。</returns>
  public T GetCopy(int index) => this[index];

  /// <summary>
  ///   查找元素首次出现的索引（0 为最旧元素）。
  /// </summary>
  /// <remarks>需外部同步（或使用 <see cref="ConcurrentFixedSizeRingBuffer{T}" /> 包装）；并发写入时结果只代表某个时间点。</remarks>
  public int IndexOf(T item)
  {
    var count = Count;
    for (var i = 0; i < count; i++)
    {
      if (EqualityComparer<T>.Default.Equals(_core.GetRef(i), item))
      {
        return i;
      }
    }

    return -1;
  }

  /// <summary>
  ///   检查缓冲区是否包含指定元素。
  /// </summary>
  /// <remarks>需外部同步（或使用 <see cref="ConcurrentFixedSizeRingBuffer{T}" /> 包装）。</remarks>
  public bool Contains(T item) => IndexOf(item) >= 0;

  /// <summary>
  ///   将缓冲区内容转换为数组。
  /// </summary>
  /// <remarks>需外部同步（或使用 <see cref="ConcurrentFixedSizeRingBuffer{T}" /> 包装）才能得到一致快照。</remarks>
  public T[] ToArray()
  {
    var count = Count;
    if (count == 0)
    {
      return [];
    }

    var result = new T[count];
    for (var i = 0; i < count; i++)
    {
      result[i] = _core.GetRef(i);
    }

    return result;
  }

  /// <summary>
  ///   清空缓冲区：内部 Head 推进到 Tail（不重置 Tail）。
  /// </summary>
  public void Clear() => _core.Clear();

  #endregion
}
