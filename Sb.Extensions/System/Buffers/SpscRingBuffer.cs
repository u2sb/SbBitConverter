using CommunityToolkit.Diagnostics;
using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace Sb.Extensions.System.Buffers;

/// <summary>单生产者 / 单读者、覆盖最旧、无锁的固定容量环形缓冲。</summary>/// <typeparam name="T">元素类型（须为 unmanaged）。</typeparam>
/// <remarks>
///   <para>
///     状态是一个 <see cref="long" />：低 32 位是 Head（读位置），高 32 位是 Tail（写位置）。
///     位置是 32 位逻辑序号、按 2^32 回绕，距离用无符号减法 <c>(uint)(Tail - Head)</c> 计算；容量为 2 的幂（8..2^30）。
///   </para>
///   <para>
///     契约：单写者（<see cref="GetWriteSpan" /> / <see cref="GetWriteMemory" /> + <see cref="Commit" />，或 <see cref="Write" /> / <see cref="Add" />）
///     与单读者（<see cref="TryPeekSpan" /> / <see cref="PeekSpan" /> / <see cref="TryPeekMemory" /> / <see cref="PeekMemory" /> + <see cref="Advance" />）。
///     多写者或多读者必须由调用方另行加锁。
///   </para>
///   <para>
///     视图只保证到下一次 <see cref="Commit" />；写端绕回覆盖后旧视图可能失效，<see cref="Advance" /> 以快照位置为准 clamp，不会吞掉未看数据。
///     <typeparamref name="T" /> 为多字结构体时，覆盖期间可能读到撕裂值，需要稳定数据请先复制。
///   </para>
/// </remarks>
public class SpscRingBuffer<T> where T : unmanaged
{
  /// <summary>
  ///   容量上限（2^30）。超过它就无法再向上取整到 2 的幂（会溢出 <see cref="int" />）。
  /// </summary>
  private const int MaxCapacity = 1 << 30;

  /// <summary>最小容量（2^3）。</summary>
  private const int MinCapacity = 8;

  private readonly T[] _buffer;
  private readonly int _mask;
  private readonly int _capacity;

  // 低 32 位 Head，高 32 位 Tail
  private long _state;

  // 累计被覆盖的元素数
  private long _overwrittenCount;

  // 当前未提交写段（单写者）：GetWriteSpan/GetWriteMemory 记录，Commit 校验
  private uint _pendingTail;
  private int _pendingLength;
  private bool _hasPending;

  /// <summary>创建环形缓冲。</summary>
  /// <param name="capacity">容量：向上取整到 2 的幂，最小 8。</param>
  /// <exception cref="ArgumentOutOfRangeException"><paramref name="capacity" /> 不大于 0，或超过 2^30。</exception>
  public SpscRingBuffer(int capacity = 1024)
  {
    if (capacity <= 0)
    {
      throw new ArgumentOutOfRangeException(nameof(capacity), capacity, "容量必须为正数。");
    }

    _capacity = CalculateCapacity(capacity);
    _buffer = new T[_capacity];
    _mask = _capacity - 1;
  }

  /// <summary>实际容量（2 的幂）。</summary>
  public int Capacity => _capacity;

  /// <summary>当前可读元素数快照。</summary>
  public int Count
  {
    get
    {
      var state = Interlocked.Read(ref _state);
      return (int)(GetTail(state) - GetHead(state));
    }
  }

  /// <summary>是否为空（快照）。</summary>
  public bool IsEmpty => Count == 0;

  /// <summary>是否已满（快照）。</summary>
  public bool IsFull => Count >= _capacity;

  /// <summary>累计被覆盖（写满后淘汰）的元素数。</summary>
  public long OverwrittenCount => Interlocked.Read(ref _overwrittenCount);

  /// <summary>当前读位置（32 位逻辑序号，可按 2^32 回绕）。</summary>
  public uint Head => GetHead(Interlocked.Read(ref _state));

  /// <summary>当前写位置（32 位逻辑序号，可按 2^32 回绕）。</summary>
  public uint Tail => GetTail(Interlocked.Read(ref _state));

  #region 写端（单写者）

  /// <summary>获取 Tail 处的连续可写 Span：只到数组末尾、不自动回绕，可能短于 <paramref name="maxLength" />。</summary>
  /// <param name="maxLength">期望的最大元素数（正数）。</param>
  /// <returns>从 Tail 到数组末尾的连续写段。</returns>
  /// <remarks>返回区域允许覆盖未读数据（覆盖环语义）；本次只能写返回长度，写完调 <see cref="Commit" />。</remarks>
  public Span<T> GetWriteSpan(int maxLength)
  {
    var (index, length) = PrepareWriteSegment(maxLength);
    return new Span<T>(_buffer, index, length);
  }

  /// <summary>获取 Tail 处的连续可写 Memory：只到数组末尾、不自动回绕，可能短于 <paramref name="maxLength" />。</summary>
  /// <param name="maxLength">期望的最大元素数（正数）。</param>
  /// <returns>从 Tail 到数组末尾的连续写段。</returns>
  public Memory<T> GetWriteMemory(int maxLength)
  {
    var (index, length) = PrepareWriteSegment(maxLength);
    return new Memory<T>(_buffer, index, length);
  }

  /// <summary>
  ///   提交最近一次 <see cref="GetWriteSpan" /> / <see cref="GetWriteMemory" /> 的写段：推进 Tail，空间不足时同一次 CAS 前移 Head 覆盖最旧数据。
  /// </summary>
  /// <param name="count">实际写入的元素数，不能超过写段长度。</param>
  /// <exception cref="ArgumentOutOfRangeException"><paramref name="count" /> 为负或超过写段长度。</exception>
  /// <exception cref="InvalidOperationException">没有待提交写段，或检测到第二个写者。</exception>
  public void Commit(int count) => CommitCore(count, out _, tryMode: false);

  /// <summary>提交写段，失败（0 字节或写段已失效）时返回 <see langword="false" /> 而不抛异常（供字节环薄封装使用）。</summary>
  /// <param name="count">实际写入的元素数。</param>
  /// <param name="start">提交成功时返回本次数据起点的逻辑位置。</param>
  /// <returns>是否真正提交。</returns>
  /// <exception cref="ArgumentOutOfRangeException"><paramref name="count" /> 为负、超过写段长度，或没有待提交写段时仍传入正数。</exception>
  public bool TryCommit(int count, out long start) => CommitCore(count, out start, tryMode: true);

  private bool CommitCore(int count, out long start, bool tryMode)
  {
    start = 0;

    if (count < 0)
    {
      throw new ArgumentOutOfRangeException(nameof(count), count, "提交数量不能为负数。");
    }

    if (!_hasPending)
    {
      if (count == 0)
      {
        return false;
      }

      if (tryMode)
      {
        throw new ArgumentOutOfRangeException(nameof(count), count, "提交数量超过写段长度。");
      }

      throw new InvalidOperationException("没有待提交的写段；请先调用 GetWriteSpan/GetWriteMemory。");
    }

    if (count > _pendingLength)
    {
      throw new ArgumentOutOfRangeException(nameof(count), count, "提交数量超过写段长度。");
    }

    if (count == 0)
    {
      _hasPending = false;
      _pendingLength = 0;
      return false;
    }

    var expectedTail = _pendingTail;

    while (true)
    {
      var state = Interlocked.Read(ref _state);
      if (GetTail(state) != expectedTail)
      {
        _hasPending = false;
        _pendingLength = 0;
        if (tryMode)
        {
          return false;
        }

        throw new InvalidOperationException("写段已失效：检测到并发写者或 Tail 被修改。");
      }

      var head = GetHead(state);
      var used = GetTail(state) - head;
      var overwritten = 0u;
      var newHead = head;

      if (used + (uint)count > (uint)_capacity)
      {
        newHead = unchecked(expectedTail + (uint)count - (uint)_capacity);
        overwritten = unchecked(newHead - head);
      }

      var newState = Pack(newHead, unchecked(expectedTail + (uint)count));
      if (Interlocked.CompareExchange(ref _state, newState, state) == state)
      {
        _hasPending = false;
        _pendingLength = 0;
        if (overwritten > 0)
        {
          Interlocked.Add(ref _overwrittenCount, overwritten);
        }

        start = expectedTail;
        return true;
      }
    }
  }

  /// <summary>循环写入全部元素；写满时覆盖最旧元素，输入超过容量时只保留最新部分。</summary>
  /// <param name="items">待写入元素。</param>
  public void Write(ReadOnlySpan<T> items)
  {
    while (!items.IsEmpty)
    {
      var span = GetWriteSpan(items.Length);
      items[..span.Length].CopyTo(span);
      Commit(span.Length);
      items = items[span.Length..];
    }
  }

  /// <summary>在末尾添加单个元素；写满时覆盖最旧元素。</summary>
  /// <param name="item">待写入元素。</param>
  public void Add(T item)
  {
    var span = GetWriteSpan(1);
    span[0] = item;
    Commit(1);
  }

  #endregion

  #region 读端（单读者）

  /// <summary>尝试查看从 Head 起最多 <paramref name="maxLength" /> 个元素的 Span 视图；不移动 Head。</summary>
  /// <param name="maxLength">窗口上限（正数）。</param>
  /// <param name="view">可读窗口；无数据时为空。</param>
  /// <param name="position">本次 Peek 的 Head 快照，供 <see cref="Advance" /> 使用。</param>
  /// <returns>有数据返回 <see langword="true" />。</returns>
  public bool TryPeekSpan(int maxLength, out RingBufferSpan<T> view, out RingBufferPosition position)
  {
    ValidatePeekLength(maxLength);

    var (head, _, count) = GetSnapshot();
    position = new RingBufferPosition(head);
    if (count == 0)
    {
      view = default;
      return false;
    }

    var length = Math.Min(maxLength, count);
    var index = (int)(head & (uint)_mask);
    var firstLength = Math.Min(length, _capacity - index);
    var secondLength = length - firstLength;
    view = new RingBufferSpan<T>(
      new Span<T>(_buffer, index, firstLength),
      secondLength == 0 ? Span<T>.Empty : new Span<T>(_buffer, 0, secondLength),
      length);
    return true;
  }

  /// <summary>查看从 Head 起最多 <paramref name="maxLength" /> 个元素的 Span 视图；不移动 Head。</summary>
  /// <param name="maxLength">窗口上限（正数）。</param>
  /// <param name="position">本次 Peek 的 Head 快照，供 <see cref="Advance" /> 使用。</param>
  /// <returns>可读窗口（同步解析优先使用）。</returns>
  /// <exception cref="InvalidOperationException">缓冲区为空。</exception>
  public RingBufferSpan<T> PeekSpan(int maxLength, out RingBufferPosition position)
  {
    if (!TryPeekSpan(maxLength, out var view, out position))
    {
      ThrowForEmpty();
    }

    return view;
  }

  /// <summary>尝试查看从 Head 起最多 <paramref name="maxLength" /> 个元素的 Memory 视图；不移动 Head。</summary>
  /// <param name="maxLength">窗口上限（正数）。</param>
  /// <param name="view">可读窗口；无数据时为空。</param>
  /// <param name="position">本次 Peek 的 Head 快照，供 <see cref="Advance" /> 使用。</param>
  /// <returns>有数据返回 <see langword="true" />。</returns>
  public bool TryPeekMemory(int maxLength, out RingBufferMemory<T> view, out RingBufferPosition position)
  {
    ValidatePeekLength(maxLength);

    var (head, _, count) = GetSnapshot();
    position = new RingBufferPosition(head);
    if (count == 0)
    {
      view = default;
      return false;
    }

    var length = Math.Min(maxLength, count);
    var index = (int)(head & (uint)_mask);
    var firstLength = Math.Min(length, _capacity - index);
    var secondLength = length - firstLength;
    view = new RingBufferMemory<T>(
      new ReadOnlyMemory<T>(_buffer, index, firstLength),
      secondLength == 0 ? ReadOnlyMemory<T>.Empty : new ReadOnlyMemory<T>(_buffer, 0, secondLength));
    return true;
  }

  /// <summary>查看从 Head 起最多 <paramref name="maxLength" /> 个元素的 Memory 视图；不移动 Head。</summary>
  /// <param name="maxLength">窗口上限（正数）。</param>
  /// <param name="position">本次 Peek 的 Head 快照，供 <see cref="Advance" /> 使用。</param>
  /// <returns>可读窗口（跨 <c>await</c> 或事件参数使用）。</returns>
  /// <exception cref="InvalidOperationException">缓冲区为空。</exception>
  public RingBufferMemory<T> PeekMemory(int maxLength, out RingBufferPosition position)
  {
    if (!TryPeekMemory(maxLength, out var view, out position))
    {
      ThrowForEmpty();
    }

    return view;
  }

  /// <summary>消费元素：以 <paramref name="position" /> 快照的 Head 为基准推进，并 clamp 到 [当前 Head, 当前 Tail]。</summary>
  /// <param name="position">Peek 返回的位置快照。</param>
  /// <param name="consumed">已消费元素数。</param>
  /// <remarks>覆盖已把 Head 前移到 target 之后时不动，避免吞掉未看数据；空环推进抛 <see cref="InvalidOperationException" />。</remarks>
  /// <exception cref="ArgumentOutOfRangeException"><paramref name="consumed" /> 为负数。</exception>
  /// <exception cref="InvalidOperationException">当前环形缓冲为空。</exception>
  public void Advance(in RingBufferPosition position, int consumed)
  {
    if (consumed < 0)
    {
      throw new ArgumentOutOfRangeException(nameof(consumed), consumed, "消费数量不能为负数。");
    }

    if (consumed == 0)
    {
      return;
    }

    var step = Math.Min(consumed, _capacity);
    var fromHead = unchecked((uint)position.Head);

    while (true)
    {
      var state = Interlocked.Read(ref _state);
      var head = GetHead(state);
      var tail = GetTail(state);

      if (head == tail)
      {
        ThrowForEmpty();
      }

      var target = unchecked(fromHead + (uint)step);
      if (IsAfter(target, tail))
      {
        target = tail;
      }

      // 目标相对当前 Head 不前进：数据已被覆盖或已消费，不能再推进
      if (IsAfter(head, target) || target == head)
      {
        return;
      }

      var newState = Pack(target, tail);
      if (Interlocked.CompareExchange(ref _state, newState, state) == state)
      {
        return;
      }
    }
  }

  #endregion

  /// <summary>
  ///   排空缓冲区：把 Head 推进到当前 Tail，不重置 Tail，也不失效在飞写段。
  /// </summary>
  /// <remarks>
  ///   与 <see cref="Commit" /> 并发时：Commit 先完成则刚提交的数据被排空；Clear 先完成则后续提交正常追加。
  ///   无锁可调用，但并发写者仍应遵守单写者契约。
  /// </remarks>
  public void Clear()
  {
    while (true)
    {
      var state = Interlocked.Read(ref _state);
      var tail = GetTail(state);
      var cleared = Pack(tail, tail);
      if (Interlocked.CompareExchange(ref _state, cleared, state) == state)
      {
        return;
      }
    }
  }

  #region 门面 / 字节环内部入口

  /// <summary>消费元素：相对给定 Head 快照推进并 clamp 到 [当前 Head, 当前 Tail]；空环或数据已被覆盖时为空操作。</summary>
  /// <param name="fromHead">消费者看到窗口时的 Head（32 位逻辑位置）。</param>
  /// <param name="consumed">已消费元素数；&lt;= 0 时为空操作。</param>
  public void AdvanceFrom(uint fromHead, int consumed)
  {
    if (consumed <= 0)
    {
      return;
    }

    var step = Math.Min(consumed, _capacity);

    while (true)
    {
      var state = Interlocked.Read(ref _state);
      var head = GetHead(state);
      var tail = GetTail(state);

      var target = unchecked(fromHead + (uint)step);
      if (IsAfter(target, tail))
      {
        target = tail;
      }

      // 目标相对当前 Head 不前进：数据已被覆盖或已消费，不能再推进
      if (IsAfter(head, target) || target == head)
      {
        return;
      }

      var newState = Pack(target, tail);
      if (Interlocked.CompareExchange(ref _state, newState, state) == state)
      {
        return;
      }
    }
  }

  /// <summary>测试用：预置 Head/Tail 逻辑位置，验证 32 位回绕。</summary>
  /// <param name="head">读位置。</param>
  /// <param name="tail">写位置。</param>
  public void SetLogicalPositionsForTest(uint head, uint tail)
  {
    if (tail - head > (uint)_capacity)
    {
      throw new ArgumentOutOfRangeException(nameof(tail), tail, "Tail 与 Head 的距离不能超过容量。");
    }

    Interlocked.Exchange(ref _state, Pack(head, tail));
    _hasPending = false;
    _pendingLength = 0;
  }

  /// <summary>在开头添加单个元素；已满时丢弃原末尾元素（门面内部使用，需外部同步）。</summary>
  internal void AddFirst(T item)
  {
    while (true)
    {
      var state = Interlocked.Read(ref _state);
      var head = GetHead(state);
      var tail = GetTail(state);
      var count = (int)(tail - head);

      var newHead = unchecked(head - 1);
      var newTail = count >= _capacity ? unchecked(tail - 1) : tail;

      _buffer[(int)(newHead & (uint)_mask)] = item;

      var newState = Pack(newHead, newTail);
      if (Interlocked.CompareExchange(ref _state, newState, state) == state)
      {
        return;
      }
    }
  }

  /// <summary>移除并返回开头元素（门面内部使用）。</summary>
  internal T RemoveFirst()
  {
    while (true)
    {
      var state = Interlocked.Read(ref _state);
      var head = GetHead(state);
      var tail = GetTail(state);
      if (head == tail)
      {
        ThrowForEmpty();
      }

      var item = _buffer[(int)(head & (uint)_mask)];
      var newState = Pack(unchecked(head + 1), tail);
      if (Interlocked.CompareExchange(ref _state, newState, state) == state)
      {
        return item;
      }
    }
  }

  /// <summary>跳过开头的 <paramref name="n" /> 个元素（门面内部使用）。</summary>
  internal void RemoveFirst(int n)
  {
    if (n < 0)
    {
      throw new ArgumentOutOfRangeException(nameof(n));
    }

    if (n == 0)
    {
      return;
    }

    while (true)
    {
      var state = Interlocked.Read(ref _state);
      var head = GetHead(state);
      var tail = GetTail(state);
      if (n > (int)(tail - head))
      {
        throw new ArgumentOutOfRangeException(nameof(n));
      }

      var newState = Pack(unchecked(head + (uint)n), tail);
      if (Interlocked.CompareExchange(ref _state, newState, state) == state)
      {
        return;
      }
    }
  }

  /// <summary>移除并返回末尾元素（门面内部使用，需外部同步）。</summary>
  internal T RemoveLast()
  {
    while (true)
    {
      var state = Interlocked.Read(ref _state);
      var head = GetHead(state);
      var tail = GetTail(state);
      if (head == tail)
      {
        ThrowForEmpty();
      }

      var last = unchecked(tail - 1);
      var item = _buffer[(int)(last & (uint)_mask)];
      var newState = Pack(head, last);
      if (Interlocked.CompareExchange(ref _state, newState, state) == state)
      {
        return item;
      }
    }
  }

  /// <summary>移除末尾的 <paramref name="n" /> 个元素（门面内部使用，需外部同步）。</summary>
  internal void RemoveLast(int n)
  {
    if (n < 0)
    {
      throw new ArgumentOutOfRangeException(nameof(n));
    }

    if (n == 0)
    {
      return;
    }

    while (true)
    {
      var state = Interlocked.Read(ref _state);
      var head = GetHead(state);
      var tail = GetTail(state);
      if (n > (int)(tail - head))
      {
        throw new ArgumentOutOfRangeException(nameof(n));
      }

      var newState = Pack(head, unchecked(tail - (uint)n));
      if (Interlocked.CompareExchange(ref _state, newState, state) == state)
      {
        return;
      }
    }
  }

  /// <summary>获取逻辑索引处的元素引用（门面内部使用，需外部同步）。</summary>
  internal ref T GetRef(int index)
  {
    var state = Interlocked.Read(ref _state);
    var head = GetHead(state);
    var count = (int)(GetTail(state) - head);
    if ((uint)index >= (uint)count)
    {
      throw new ArgumentOutOfRangeException(nameof(index));
    }

    return ref _buffer[(int)((head + (uint)index) & (uint)_mask)];
  }

  #endregion

  #region 状态机

  /// <summary>按逻辑起点与长度构造只读窗口（最多两段）；不移动 Head。</summary>
  /// <param name="start">逻辑起点（32 位序号）。</param>
  /// <param name="length">窗口长度，不能超过容量。</param>
  /// <returns>只读窗口；长度为 0 时返回空。</returns>
  public RingBufferMemory<T> GetWindow(uint start, int length)
  {
    if (length <= 0)
    {
      return default;
    }

    var index = (int)(start & (uint)_mask);
    var firstLength = Math.Min(length, _capacity - index);
    var secondLength = length - firstLength;
    var first = new ReadOnlyMemory<T>(_buffer, index, firstLength);
    var second = secondLength == 0
      ? ReadOnlyMemory<T>.Empty
      : new ReadOnlyMemory<T>(_buffer, 0, secondLength);
    return new RingBufferMemory<T>(first, second);
  }

  /// <summary>一次性读取同一状态字下的 Head、Tail 与可读元素数。</summary>
  /// <returns>逻辑读位置、写位置与可读元素数。</returns>
  public (uint Head, uint Tail, int Count) GetSnapshot()
  {
    var state = Interlocked.Read(ref _state);
    var head = GetHead(state);
    var tail = GetTail(state);
    return (head, tail, (int)(tail - head));
  }

  private (int Index, int Length) PrepareWriteSegment(int maxLength)
  {
    if (maxLength <= 0)
    {
      throw new ArgumentOutOfRangeException(nameof(maxLength), maxLength, "请求长度必须为正数。");
    }

    var tail = GetTail(Interlocked.Read(ref _state));
    var index = (int)(tail & (uint)_mask);
    var length = Math.Min(maxLength, _capacity - index);

    _pendingTail = tail;
    _pendingLength = length;
    _hasPending = true;
    return (index, length);
  }

  private static void ValidatePeekLength(int maxLength)
  {
    if (maxLength <= 0)
    {
      throw new ArgumentOutOfRangeException(nameof(maxLength), maxLength, "窗口长度必须为正数。");
    }
  }

  private static int CalculateCapacity(int size)
  {
    // 上界校验必需：入参大于 2^30 时向上取整会溢出为负数，落进 size < 8 分支并静默把容量变成 8。
    if (size > MaxCapacity)
    {
      throw new ArgumentOutOfRangeException(nameof(size),
        $"Capacity request {size} exceeds the supported upper bound {MaxCapacity} (2^30); "
        + "rounding it up to a power of two would overflow Int32 and silently degrade to 8.");
    }

    size--;
    size |= size >> 1;
    size |= size >> 2;
    size |= size >> 4;
    size |= size >> 8;
    size |= size >> 16;
    size += 1;

    return size < MinCapacity ? MinCapacity : size;
  }

  private static long Pack(uint head, uint tail) => (long)(((ulong)tail << 32) | head);

  private static uint GetHead(long state) => (uint)state;

  private static uint GetTail(long state) => (uint)(state >> 32);

  /// <summary>32 位序号的新旧比较：距离小于 2^31 时成立（容量不超过 2^30，调用点都满足）。</summary>
  private static bool IsAfter(uint value, uint reference) => unchecked((int)(value - reference)) > 0;

  private static void ThrowForEmpty() => ThrowHelper.ThrowInvalidOperationException("RingBuffer is empty.");

  #endregion
}
