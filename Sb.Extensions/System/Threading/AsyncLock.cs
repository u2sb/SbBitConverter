using System;
using System.Threading;
using System.Threading.Tasks;

// https://raw.githubusercontent.com/neosmart/AsyncLock/refs/heads/master/AsyncLock/AsyncLock.cs


// ReSharper disable ClassNeverInstantiated.Global
// ReSharper disable UnusedMember.Global
// ReSharper disable InconsistentNaming

namespace Sb.Extensions.System.Threading;

/// <summary>可重入异步锁：无竞争时仅 1 到 2 次 CAS，竞争时经信号量唤醒。</summary>
/// <remarks>
///   每次获取都会因 <c>AsyncLocal&lt;long&gt;</c> 装箱产生一次分配，并非零分配；释放必须 LIFO，乱序或跨上下文释放会抛 <see cref="SynchronizationLockException" />，句柄须在获取它的上下文中释放。
///   抛出该异常后实例状态已不可信，应弃用并重建。
/// </remarks>
public sealed class AsyncLock : IDisposable
{
  /// <summary>当前执行上下文最近一次获取本锁的密钥。</summary>
  /// <remarks>必须按实例持有：若为 <c>static</c>，两个实例的密钥空间会重叠，别的实例的密钥会被误判为本实例的重入。</remarks>
  private readonly AsyncLocal<long> _asyncId = new();

  /// <summary>只保护 <see cref="ReleaseLock" /> 与 <see cref="Dispose" />：释放协议是多步状态转换，需要串行化；所有权仲裁已完全由 CAS 完成。</summary>
  private readonly SemaphoreSlim _gate = new(1, 1);

  /// <summary>锁完全释放（深度归零）时释放一个信号，唤醒慢路径等待者。</summary>
  private readonly SemaphoreSlim _signal = new(0, int.MaxValue);

  /// <summary>当前上下文的持有深度；只经 <see cref="Interlocked" /> 修改。</summary>
  private int _depth;

  /// <summary>释放闸门（0/1）；只经 <see cref="Interlocked" /> 读写。</summary>
  private int _disposed;

  /// <summary>单调递增的密钥发生器（0 保留给"未持有"）。</summary>
  private long _nextKey = 1;

  /// <summary>当前持有者的密钥（0 = 未持有）；只经 <see cref="Interlocked" /> 转换，禁止裸读写。</summary>
  private long _ownerKey;

  /// <summary>释放锁的底层同步原语（幂等），必须在所有句柄释放后调用。</summary>
  /// <remarks>释放后再调用 <see cref="Lock" /> / <see cref="LockAsync" /> 会抛 <see cref="ObjectDisposedException" />；释放后再释放存量句柄会被静默忽略，不应依赖该行为。</remarks>
  public void Dispose()
  {
    if (Interlocked.Exchange(ref _disposed, 1) == 1)
    {
      return;
    }

    _gate.Wait();
    try
    {
      _signal.Dispose();
    }
    finally
    {
      _gate.Dispose();
    }
  }

  private void ThrowIfDisposed()
  {
    if (Volatile.Read(ref _disposed) == 1)
    {
      throw new ObjectDisposedException(nameof(AsyncLock));
    }
  }

  /// <summary>
  ///   原子读取当前所有权密钥（不做裸读，32 位进程亦安全）。
  /// </summary>
  private long ReadOwnerKey() => Interlocked.CompareExchange(ref _ownerKey, 0, 0);

  /// <summary>异步获取锁；无竞争时同步返回。</summary>
  /// <param name="cancellationToken">取消令牌。</param>
  /// <exception cref="OperationCanceledException">等待期间取消。</exception>
  /// <remarks>每次获取因 <c>AsyncLocal&lt;long&gt;</c> 装箱分配一次；取消只在需要等待时生效。</remarks>
  public ValueTask<InnerLock> LockAsync(CancellationToken cancellationToken = default)
  {
    ThrowIfDisposed();

    var oldKey = _asyncId.Value;
    var newKey = Interlocked.Increment(ref _nextKey);
    // 必须在任何 await 前写入：子方法与异步续体里的写不回传父上下文。
    _asyncId.Value = newKey;

    var inner = new InnerLock(this, oldKey, newKey);

    // 快/慢路径共用同一个 CAS 仲裁点。
    if (TryEnter(newKey, oldKey))
    {
      return new ValueTask<InnerLock>(inner);
    }

    return SlowLockAsync(inner, oldKey, newKey, cancellationToken);
  }

  /// <summary>同步获取锁。</summary>
  /// <param name="cancellationToken">取消令牌。</param>
  /// <exception cref="OperationCanceledException">等待期间取消。</exception>
  /// <remarks>每次获取因 <c>AsyncLocal&lt;long&gt;</c> 装箱分配一次；能立即获得时忽略已取消的令牌。</remarks>
  public InnerLock Lock(CancellationToken cancellationToken = default)
  {
    ThrowIfDisposed();

    var oldKey = _asyncId.Value;
    var newKey = Interlocked.Increment(ref _nextKey);
    _asyncId.Value = newKey;

    var inner = new InnerLock(this, oldKey, newKey);

    if (TryEnter(newKey, oldKey))
    {
      return inner;
    }

    try
    {
      while (!TryEnter(newKey, oldKey))
      {
        _signal.Wait(cancellationToken);
      }

      return inner;
    }
    catch
    {
      // 取消/失败：不把未生效的令牌留在上下文。
      _asyncId.Value = oldKey;
      throw;
    }
  }

  private static async ValueTask<InnerLock> SlowLockAsync(
    InnerLock inner,
    long oldKey,
    long newKey,
    CancellationToken ct)
  {
    var parent = inner.Parent;

    try
    {
      while (!parent.TryEnter(newKey, oldKey))
      {
        await parent._signal.WaitAsync(ct).ConfigureAwait(false);
      }

      return inner;
    }
    catch
    {
      // 失败/取消：不把未生效的令牌留在上下文。
      // （异步续体里回写的 AsyncLocal 不保证能回传到调用方上下文；但残留密钥永不等于 _ownerKey，
      //   因此不会造成"误判可重入"，只影响诊断信息。）
      parent._asyncId.Value = oldKey;
      throw;
    }
  }

  /// <summary>唯一所有权仲裁点：所有权只经 CAS 转换，快路径与慢路径共用。</summary>
  /// <remarks><paramref name="oldKey" /> 是当前上下文前一次获取的密钥（首次为 0）；<c>_ownerKey == oldKey</c> 时可重入，<c>_ownerKey == 0</c> 时可首次获取。</remarks>
  private bool TryEnter(long newKey, long oldKey)
  {
    while (true)
    {
      var current = ReadOwnerKey();

      if (current == 0)
      {
        // 首次获取：CAS 从 0 转到 newKey，是唯一入口。
        if (Interlocked.CompareExchange(ref _ownerKey, newKey, 0) == 0)
        {
          Interlocked.Exchange(ref _depth, 1);
          return true;
        }

        // 输给另一个并发获取者：重新判断（可能是可重入/不可获取）。
        continue;
      }

      if (oldKey != 0 && current == oldKey)
      {
        // 重入：CAS 从 oldKey 转到 newKey，深度同协议递增。
        if (Interlocked.CompareExchange(ref _ownerKey, newKey, oldKey) == oldKey)
        {
          Interlocked.Increment(ref _depth);
          return true;
        }

        continue;
      }

      return false;
    }
  }

  /// <summary>
  ///   释放锁。调用方必须持有 <see cref="_gate" />。
  /// </summary>
  internal void ReleaseLock(long oldKey, long newKey)
  {
    // 防护双重释放（包括 struct 复制场景）：_depth == 0 表示锁未被持有
    if (Volatile.Read(ref _depth) == 0)
    {
      return;
    }

    // 所有权校验：防止旧 InnerLock 副本窃取他人持有的锁
    if (ReadOwnerKey() != newKey)
    {
      // 所有权不匹配时不能静默 return：那会让 _depth 永不归零、_signal 永不释放，
      // 后续等待者永久挂起且没有诊断。LIFO 乱序、过期句柄、伪重入都会触发此分支，
      // 统一抛 SynchronizationLockException（与 Monitor.Exit 语义一致）。
      throw new SynchronizationLockException(
        "AsyncLock 的释放必须满足 LIFO（后获取的先释放）：当前句柄不是持有者。"
        + "继续释放会残留 _depth 并使后续等待者永久挂起。"
        + "若在持锁期间用 Task.Run 起并行子任务并再次取锁，会触发此异常（伪重入不受支持，请勿跨上下文复用句柄）。");
    }

    if (Interlocked.Decrement(ref _depth) == 0)
    {
      // 终态：CAS 将 newKey 归零。失败说明所有权被并发转移（伪重入），回滚深度并抛异常。
      if (Interlocked.CompareExchange(ref _ownerKey, 0, newKey) != newKey)
      {
        Interlocked.Increment(ref _depth);
        throw new SynchronizationLockException(
          "检测到 AsyncLocal 伪重入：持锁期间并行子任务获取了同一把锁，所有权已被并发迁移。"
          + "实例状态已不可信，应弃用重建。");
      }

      _signal.Release();
    }
    else
    {
      // 重入释放：回填外层密钥。
      // 只在非终态回填：终态时重入判定走首次获取分支，额外写一次 AsyncLocal 会给每次锁循环增加一次装箱。
      // _ownerKey 与外层密钥必须同时恢复，否则同上下文取内层、放内层、再取会被判非重入而自死锁。
      Interlocked.Exchange(ref _ownerKey, oldKey);
      _asyncId.Value = oldKey;
    }
  }

  /// <summary><see cref="InnerLock.DisposeAsync" /> 的慢路径：等待 <c>_gate</c> 后释放。</summary>
  /// <remarks>async 方法体内的 <see cref="AsyncLocal{T}" /> 写入不会回传调用方，令牌回填已在 <see cref="InnerLock.DisposeAsync" /> 中同步完成，该方法只做释放状态转换。</remarks>
  private async ValueTask DisposeUnderGateAsync(long oldKey, long newKey)
  {
    try
    {
      await _gate.WaitAsync().ConfigureAwait(false);
    }
    catch (ObjectDisposedException)
    {
      return;
    }

    try
    {
      ReleaseLock(oldKey, newKey);
    }
    finally
    {
      _gate.Release();
    }
  }

  #region InnerLock

  /// <summary>锁的句柄，通过 <see cref="IDisposable.Dispose" /> 或 <see cref="IAsyncDisposable.DisposeAsync" /> 释放。</summary>
  /// <remarks>句柄是 <c>struct</c>：复制后只释放其中一份，并且必须在获取它的上下文中释放。</remarks>
  public readonly struct InnerLock : IDisposable, IAsyncDisposable
  {
    internal readonly AsyncLock Parent;
    internal readonly long OldKey;
    internal readonly long NewKey;

    internal InnerLock(AsyncLock parent, long oldKey, long newKey)
    {
      Parent = parent;
      OldKey = oldKey;
      NewKey = newKey;
    }

    /// <inheritdoc />
    public void Dispose()
    {
      var parent = Parent;
      try
      {
        parent._gate.Wait();
      }
      catch (ObjectDisposedException)
      {
        return;
      }

      try
      {
        parent.ReleaseLock(OldKey, NewKey);
      }
      finally
      {
        parent._gate.Release();
      }
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
      var parent = Parent;

      // AsyncLocal 的写入在 async 方法体内不会回传调用方（即使同步完成），因此令牌回填放在
      // 非 async 的 DisposeAsync 包装里，且仅在重入释放（depth > 1）时发生；终态释放不需要回填，
      // 这样非重入的异步释放不新增装箱分配。
      if (Volatile.Read(ref parent._depth) > 1)
      {
        parent._asyncId.Value = OldKey;
      }

      // 快路径：_gate 立即可用，全程同步完成，不进入 async 状态机。
      try
      {
        if (parent._gate.Wait(0))
        {
          try
          {
            parent.ReleaseLock(OldKey, NewKey);
          }
          finally
          {
            parent._gate.Release();
          }

          return default;
        }
      }
      catch (ObjectDisposedException)
      {
        // 与既有语义一致：父锁已释放时，释放存量句柄被静默忽略。
        return default;
      }

      // 慢路径：_gate 正被并发释放占用（合法用法下极少见，仅多上下文并发释放时出现）。
      return parent.DisposeUnderGateAsync(OldKey, NewKey);
    }
  }

  #endregion
}
