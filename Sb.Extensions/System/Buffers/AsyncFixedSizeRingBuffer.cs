using Sb.Extensions.System.Threading;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Sb.Extensions.System.Buffers;

/// <summary><see cref="FixedSizeRingBuffer{T}" /> 的异步锁包装：通过 <see cref="Lock" /> / <see cref="LockAsync" /> 获取独占访问句柄。</summary>
/// <remarks>持有句柄期间只有当前上下文可以操作门面缓冲区；<c>using</c> / <c>await using</c> 均可。无锁收益只在直接使用 <see cref="SpscRingBuffer{T}" /> 时体现。</remarks>
public sealed class AsyncFixedSizeRingBuffer<T> : IDisposable, IAsyncDisposable where T : unmanaged
{
  private readonly AsyncLock _asyncLock = new();
  private readonly FixedSizeRingBuffer<T> _inner;

  /// <inheritdoc cref="FixedSizeRingBuffer{T}(int)" />
  public AsyncFixedSizeRingBuffer(int capacity = 1024)
  {
    _inner = new FixedSizeRingBuffer<T>(capacity);
  }

  /// <inheritdoc cref="FixedSizeRingBuffer{T}.Capacity" />
  public int Capacity => _inner.Capacity;

  /// <summary>释放底层锁；释放后调用 <see cref="Lock" /> / <see cref="LockAsync" /> 会抛 <see cref="ObjectDisposedException" />。</summary>
  /// <remarks>释放后再释放存量句柄会被静默忽略，不应依赖该行为做资源管理。</remarks>
  public ValueTask DisposeAsync()
  {
    Dispose();
    return default;
  }

  /// <inheritdoc />
  public void Dispose() => _asyncLock.Dispose();

  /// <summary>异步获取锁，返回可被 <c>await using</c> 的句柄；句柄有效期内独占内部缓冲区。</summary>
  /// <param name="cancellationToken">等待期间的取消令牌。</param>
  /// <remarks>取消只在需要等待时生效：可立即获得锁时即使令牌已取消也会成功返回；等待期间取消抛 <see cref="OperationCanceledException" /> 且不返回句柄。</remarks>
  public ValueTask<LockHandle> LockAsync(CancellationToken cancellationToken = default) =>
    LockAsyncCore(cancellationToken);

  private async ValueTask<LockHandle> LockAsyncCore(CancellationToken ct)
  {
    var innerLock = await _asyncLock.LockAsync(ct).ConfigureAwait(false);
    return new LockHandle(_inner, innerLock);
  }

  /// <summary>同步获取锁，返回可被 <c>using</c> 的句柄。</summary>
  /// <param name="cancellationToken">等待期间的取消令牌。</param>
  /// <remarks>取消与释放语义同 <see cref="LockAsync" />。</remarks>
  public LockHandle Lock(CancellationToken cancellationToken = default)
  {
    var innerLock = _asyncLock.Lock(cancellationToken);
    return new LockHandle(_inner, innerLock);
  }

  /// <summary>持有锁期间的句柄，同时实现 <see cref="IDisposable" /> 与 <see cref="IAsyncDisposable" />。</summary>
  /// <remarks>句柄必须在获取它的上下文中释放；用同步 <c>using</c> 包裹异步获取的句柄时，<see cref="Dispose" /> 会短暂同步阻塞在锁门上。缓冲区释放后再释放句柄会被静默忽略。</remarks>
  public readonly struct LockHandle(FixedSizeRingBuffer<T> buffer, AsyncLock.InnerLock innerLock)
    : IDisposable, IAsyncDisposable
  {
    /// <summary>
    ///   持有锁期间的内部缓冲区引用，可安全读写。
    /// </summary>
    public FixedSizeRingBuffer<T> Buffer { get; } = buffer;

    /// <inheritdoc />
    public void Dispose() => innerLock.Dispose();

    /// <inheritdoc />
    public ValueTask DisposeAsync() => innerLock.DisposeAsync();
  }
}
