using Sb.Extensions.System.Buffers;
using Sb.Extensions.System.Threading;
using Xunit;

namespace SbBitConverter.Tests.Tests;

/// <summary>并发/锁测试集合常量（供集合定义与各测试类共用）。</summary>
internal static class B1FixCollections
{
  /// <summary>并发与缓冲测试集合名称。</summary>
  public const string Name = "B1 并发与缓冲修复";
}

/// <summary>并发与缓冲测试禁止并行：stress 计时与全局 <c>BestArrayPool</c>、SpinLock 状态敏感。</summary>
[CollectionDefinition(B1FixCollections.Name, DisableParallelization = true)]
public sealed class B1FixCollection
{
}

/// <summary>验证 <see cref="AsyncLock" /> 的互斥、重入令牌回填、取消语义与伪重入检测。</summary>
/// <remarks>快路径与慢路径的读改写必须互斥；释放内层后令牌须回填，否则同上下文再次获取会自死锁。</remarks>
[Collection(B1FixCollections.Name)]
public sealed class AsyncLockFixTests
{
  /// <summary>外层持有时「取内层、放内层、再取」必须不阻塞。</summary>
  /// <remarks>若令牌停在内层密钥，再次 <c>Lock</c> 会被判为非重入并等待只在外层释放时发出的信号，导致同上下文永久阻塞。</remarks>
  [Fact]
  public async Task Reentrant_AfterInnerRelease_DoesNotBlock()
  {
    using var asyncLock = new AsyncLock();

    var run = Task.Run(() =>
    {
      using (asyncLock.Lock())
      {
        var inner = asyncLock.Lock();
        inner.Dispose();

        // 外层尚未释放时应能重入，不应阻塞。
        using (asyncLock.Lock())
        {
        }
      }
    });

    await run.WaitAsync(TimeSpan.FromSeconds(5));
  }

  /// <summary>异步路径同样必须在放内层后可重入（外层持有时「取内层、放内层、再取」）。</summary>
  /// <remarks><c>AsyncLocal</c> 的写入在 async 方法体内不会回传给调用方，因此令牌回填需放在非 async 的包装方法中，否则回填丢失会导致再次获取被判非重入并自死锁。</remarks>
  [Fact]
  public async Task Reentrant_Async_AfterInnerRelease_DoesNotBlock()
  {
    using var asyncLock = new AsyncLock();

    var run = Task.Run(async () =>
    {
      using (await asyncLock.LockAsync())
      {
        var inner = await asyncLock.LockAsync();
        await inner.DisposeAsync();

        // 外层未释放时 _signal 不会发出，重入获取不应等待。
        using (await asyncLock.LockAsync())
        {
        }
      }
    });

    await run.WaitAsync(TimeSpan.FromSeconds(5));
  }

  /// <summary>8 线程（4 同步、4 异步）并发获取同一把锁，临界区内计数必须始终为 1。</summary>
  /// <remarks>快速路径与慢路径的读改写必须互斥，否则会出现双持有并在释放时抛 <c>SynchronizationLockException</c>。</remarks>
  [Fact]
  public async Task Stress_MutualExclusion_NoDoubleEntry()
  {
    using var asyncLock = new AsyncLock();

    const int workerCount = 8;
    const int iterations = 25_000;
    var barrier = new Barrier(workerCount);
    var inside = 0;
    var violations = 0;

    void EnterCriticalSection()
    {
      if (Interlocked.Increment(ref inside) != 1)
      {
        Interlocked.Increment(ref violations);
      }

      // 加宽临界区窗口，放大竞态。
      Thread.SpinWait(40);
      Interlocked.Decrement(ref inside);
    }

    var workers = new Task[workerCount];
    for (var i = 0; i < workerCount; i++)
    {
      if ((i & 1) == 0)
      {
        workers[i] = Task.Run(async () =>
        {
          barrier.SignalAndWait(TimeSpan.FromSeconds(30));
          for (var n = 0; n < iterations; n++)
          {
            using (await asyncLock.LockAsync())
            {
              EnterCriticalSection();
            }
          }
        });
      }
      else
      {
        // 同步路径使用独立线程，避免阻塞式等待占满线程池而饿死异步续体。
        workers[i] = Task.Factory.StartNew(
          () =>
          {
            barrier.SignalAndWait(TimeSpan.FromSeconds(30));
            for (var n = 0; n < iterations; n++)
            {
              using (asyncLock.Lock())
              {
                EnterCriticalSection();
              }
            }
          },
          CancellationToken.None,
          TaskCreationOptions.LongRunning,
          TaskScheduler.Default);
      }
    }

    await Task.WhenAll(workers).WaitAsync(TimeSpan.FromSeconds(120));

    Assert.Equal(0, Volatile.Read(ref violations));
  }

  /// <summary>
  ///   取消语义：等待期间取消抛 <see cref="OperationCanceledException" />，且锁保持可用（不会残留深度/信号）。
  /// </summary>
  [Fact]
  public async Task CanceledWaiter_LeavesLockUsable()
  {
    using var asyncLock = new AsyncLock();
    var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

    var holder = Task.Run(async () =>
    {
      using (await asyncLock.LockAsync())
      {
        held.SetResult();
        await release.Task.ConfigureAwait(false);
      }
    });

    await held.Task.WaitAsync(TimeSpan.FromSeconds(10));

    using (var cts = new CancellationTokenSource())
    {
      cts.Cancel();
      await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
      {
        await asyncLock.LockAsync(cts.Token);
      });
    }

    release.SetResult();
    await holder.WaitAsync(TimeSpan.FromSeconds(10));

    // 取消后锁仍可获取（_depth / _signal 未被破坏）。
    using (asyncLock.Lock())
    {
    }
  }

  /// <summary>伪重入（<c>AsyncLocal</c> 流入 <c>Task.Run</c> 子任务）必须抛异常，而不是静默双持有。</summary>
  /// <remarks>句柄必须在获取它的上下文中释放；持锁期间子任务不能再次获取同一把锁。</remarks>
  [Fact]
  public async Task PseudoReentrancy_FromChildTask_FailsLoudlyOnRelease()
  {
    using var asyncLock = new AsyncLock();

    var outer = asyncLock.Lock();
    var childAcquired = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var releaseChild = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

    var child = Task.Run(async () =>
    {
      // AsyncLocal 会流入子任务，子任务因此被判为可重入并并发进入临界区，属上游已知限制。
      using (asyncLock.Lock())
      {
        childAcquired.SetResult();
        await releaseChild.Task.ConfigureAwait(false);
      }
    });

    await childAcquired.Task.WaitAsync(TimeSpan.FromSeconds(10));

    // 所有权已转移到子任务，父上下文释放自己的句柄必须抛异常。
    Assert.Throws<SynchronizationLockException>(() => outer.Dispose());

    releaseChild.SetResult();
    await child.WaitAsync(TimeSpan.FromSeconds(10));

    // 按 LIFO 补齐后实例仍可恢复使用。
    outer.Dispose();
    using (asyncLock.Lock())
    {
    }
  }
}

/// <summary><see cref="ConcurrentFixedSizeRingBuffer{T}" /> 的所有入口必须用 <c>try/finally</c> 释放 <see cref="SpinLock" />。</summary>
/// <remarks>临界区内抛异常后 <c>Exit</c> 不可达会让实例永久自旋，后续入口在其它线程上永不返回。</remarks>
[Collection(B1FixCollections.Name)]
public sealed class ConcurrentRingBufferFixTests
{
  /// <summary>
  ///   一次抛异常的调用之后，<c>Count</c> 必须在硬超时内返回。
  ///   <para>临界区异常路径必须释放 <see cref="SpinLock" />，否则另一线程会永久自旋。</para>
  /// </summary>
  [Fact]
  public async Task ThrowingCall_ReleasesSpinLock()
  {
    var buffer = new ConcurrentFixedSizeRingBuffer<int>(8);
    buffer.AddLast(1);

    Assert.Throws<ArgumentOutOfRangeException>(() => buffer.RemoveFirst(100));

    var count = await RunWithTimeoutAsync(() => buffer.Count, TimeSpan.FromSeconds(5));
    Assert.Equal(1, count);
  }

  /// <summary>逐一验证会抛异常的入口：空移除、非法数量、越界索引。</summary>
  /// <remarks>空移除必须在空实例上验证，非空时 <c>RemoveFirst()</c>/<c>RemoveLast()</c> 会移除元素；<c>RemoveFirst(0)</c>、<c>RemoveLast(0)</c>、<c>RemoveFirst(n == Count)</c> 是合法边界，应检查不抛且 <c>Count</c> 正确。</remarks>
  [Fact]
  public async Task ArbitraryThrowingEntries_AllReleaseSpinLock()
  {
    // ── 空移除：只能在空实例上验证（InvalidOperationException） ──
    var empty = new ConcurrentFixedSizeRingBuffer<int>(8);

    Assert.Throws<InvalidOperationException>(() => empty.RemoveFirst());
    Assert.Equal(0, await RunWithTimeoutAsync(() => empty.Count, TimeSpan.FromSeconds(5)));

    Assert.Throws<InvalidOperationException>(() => empty.RemoveLast());
    Assert.Equal(0, await RunWithTimeoutAsync(() => empty.Count, TimeSpan.FromSeconds(5)));

    // ── 非法参数 / 越界索引：异常先于状态修改，可复用同一个非空实例 ──
    var buffer = new ConcurrentFixedSizeRingBuffer<int>(8);
    buffer.AddLastRange([1, 2, 3]);

    Assert.Throws<ArgumentOutOfRangeException>(() => buffer.RemoveFirst(-1));
    Assert.Equal(3, await RunWithTimeoutAsync(() => buffer.Count, TimeSpan.FromSeconds(5)));

    Assert.Throws<ArgumentOutOfRangeException>(() => buffer.RemoveFirst(4)); // n > Count
    Assert.Equal(3, await RunWithTimeoutAsync(() => buffer.Count, TimeSpan.FromSeconds(5)));

    Assert.Throws<ArgumentOutOfRangeException>(() => buffer.RemoveLast(99));
    Assert.Equal(3, await RunWithTimeoutAsync(() => buffer.Count, TimeSpan.FromSeconds(5)));

    Assert.Throws<ArgumentOutOfRangeException>(() => buffer.GetCopy(99));
    Assert.Equal(3, await RunWithTimeoutAsync(() => buffer.Count, TimeSpan.FromSeconds(5)));

    Assert.Throws<ArgumentOutOfRangeException>(() =>
    {
      _ = buffer[99];
    });
    Assert.Equal(3, await RunWithTimeoutAsync(() => buffer.Count, TimeSpan.FromSeconds(5)));

    // ── 合法边界（不抛）：n == 0 / n == Count，且锁仍可用 ──
    buffer.RemoveFirst(0);
    buffer.RemoveLast(0);
    Assert.Equal(3, await RunWithTimeoutAsync(() => buffer.Count, TimeSpan.FromSeconds(5)));

    buffer.RemoveLast(3); // n == Count 合法
    Assert.Equal(0, await RunWithTimeoutAsync(() => buffer.Count, TimeSpan.FromSeconds(5)));
  }

  /// <summary>新增 <c>GetCopy</c>：锁内复制，返回独立值；与 <c>ref</c> 索引器读取一致。</summary>
  [Fact]
  public void GetCopy_ReturnsSnapshotValue()
  {
    var buffer = new ConcurrentFixedSizeRingBuffer<int>(8);
    buffer.AddLastRange([10, 20, 30]);

    Assert.Equal(10, buffer.GetCopy(0));
    Assert.Equal(30, buffer.GetCopy(2));

    // ref 索引器写入后，GetCopy 读到新值。
    buffer[1] = 99;
    Assert.Equal(99, buffer.GetCopy(1));
  }

  private static async Task<T> RunWithTimeoutAsync<T>(Func<T> func, TimeSpan timeout)
  {
    // 放到独立线程执行：若 SpinLock 泄漏，该线程会永久自旋；测试用 WaitAsync 判红而不是挂死 testhost。
    var task = Task.Factory.StartNew(func, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    return await task.WaitAsync(timeout);
  }
}

/// <summary>
///   <see cref="AsyncFixedSizeRingBuffer{T}.LockHandle" /> 必须同时实现
///   <see cref="IDisposable" /> 与 <see cref="IAsyncDisposable" />，并固定取消/Dispose 语义。
/// </summary>
[Collection(B1FixCollections.Name)]
public sealed class AsyncRingBufferFixTests
{
  /// <summary>验证 <c>LockHandle</c> 支持同步 <c>using</c> 并在释放后生效。</summary>
  [Fact]
  public void LockHandle_SupportsSyncUsing_AndReleases()
  {
    using var buffer = new AsyncFixedSizeRingBuffer<int>(8);

    using (var handle = buffer.Lock())
    {
      handle.Buffer.AddLast(42);
    }

    // 已释放：能再次获取并看到数据。
    using (var handle = buffer.Lock())
    {
      Assert.Equal(1, handle.Buffer.Count);
      Assert.Equal(42, handle.Buffer[0]);
    }
  }

  /// <summary>异步获取 + 同步 using 也可编译（接口同时存在），且释放生效。</summary>
  [Fact]
  public async Task LockHandle_AsyncAcquire_WithSyncUsing_Releases()
  {
    using var buffer = new AsyncFixedSizeRingBuffer<int>(8);

    using (var handle = await buffer.LockAsync())
    {
      handle.Buffer.AddLast(7);
    }

    using (var handle = buffer.Lock())
    {
      Assert.Equal(1, handle.Buffer.Count);
    }
  }

  /// <summary>取消语义：等待期间取消抛 OCE、不返回句柄，之后缓冲区仍可正常使用。</summary>
  [Fact]
  public async Task LockAsync_CanceledWaiter_Throws_AndBufferStaysUsable()
  {
    using var buffer = new AsyncFixedSizeRingBuffer<int>(8);
    var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

    var holder = Task.Run(async () =>
    {
      using (await buffer.LockAsync())
      {
        held.SetResult();
        await release.Task.ConfigureAwait(false);
      }
    });

    await held.Task.WaitAsync(TimeSpan.FromSeconds(10));

    using (var cts = new CancellationTokenSource())
    {
      cts.Cancel();
      await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
      {
        await buffer.LockAsync(cts.Token);
      });
    }

    release.SetResult();
    await holder.WaitAsync(TimeSpan.FromSeconds(10));

    using (var handle = buffer.Lock())
    {
      handle.Buffer.AddLast(1);
    }
  }

  /// <summary>Dispose 语义：缓冲区释放后获取锁抛 <see cref="ObjectDisposedException" />。</summary>
  [Fact]
  public void AfterDispose_Lock_ThrowsObjectDisposed()
  {
    var buffer = new AsyncFixedSizeRingBuffer<int>(8);
    buffer.Dispose();

    Assert.Throws<ObjectDisposedException>(() => buffer.Lock());
  }

  /// <summary>Dispose 语义（异步入口）：释放后 <c>LockAsync</c> 返回 faulted task，<c>await</c> 抛 ODE。</summary>
  [Fact]
  public async Task AfterDispose_LockAsync_ThrowsObjectDisposed()
  {
    var buffer = new AsyncFixedSizeRingBuffer<int>(8);
    buffer.Dispose();

    await Assert.ThrowsAsync<ObjectDisposedException>(async () =>
    {
      await buffer.LockAsync();
    });
  }
}
