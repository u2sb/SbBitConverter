# 缓冲与线程

这一页只说清楚哪些结构能跨线程、哪些不能，以及各自的代价。完整签名见 [API 参考](../reference/api.md)。

## 位视图

`byte` 是最小可寻址单位，位操作需要一层视图：

```csharp
Span<byte> buffer = stackalloc byte[4];

BitSpan bits = buffer.AsBitSpan();
bits[3] = true;
bits.SetAll(false);

var value = bits.GetUInt32(0, 16, BitOrder.Lsb0);
```

| 类型 | 底层 | 跨 `await` |
|---|---|---|
| `BitSpan` | `Span<byte>` | 否，`ref struct` |
| `ReadOnlyBitSpan` | `ReadOnlySpan<byte>` | 否 |
| `BitMemory` | `Memory<byte>` | 是 |

位索引固定 LSB0：第 0 位是第一个字节的最低位。`BitOrder` 只影响 `GetUInt32` 这类“跨字节拼数值”的接口，不影响索引本身。

`BitMemory` 用来把线圈、离散输入这类位数据从协议层带到业务层。它持有 `Memory<byte>`，可以存进类字段、可以跨 `await`。

## 环形缓冲

核心只有 `SpscRingBuffer<T>`：单生产者、单读者、无锁、定容，写满时覆盖最旧的数据。

```csharp
var ring = new SpscRingBuffer<byte>(64 * 1024);
```

其余几个是不同使用姿势的外壳：

| 类型 | 线程安全 | 适用 |
|---|---|---|
| `SpscRingBuffer<T>` | 单生产者 + 单读者 | 采集线程写、处理线程读 |
| `FixedSizeRingBuffer<T>` | 否 | 单线程；需要 `IReadOnlyList<T>` 时用 |
| `ConcurrentFixedSizeRingBuffer<T>` | 是，`SpinLock` | 多线程但竞争不激烈 |
| `AsyncFixedSizeRingBuffer<T>` | 是，异步锁 | 读写都要 `await`；`LockAsync()` 返回句柄 |

`FixedSizeRingBuffer<byte>` 另有 `ReadFromStream` / `WriteToStream` 扩展。别的元素类型没有流桥接。

读的时候拿到的是两段式视图（`RingBufferSpan<T>` / `RingBufferMemory<T>`），环回绕时数据不连续，别假设一次 `Span` 能拿全。`RingBufferMemory<T>` 可以转成 `ReadOnlySequence<T>`，适合交给 `PipeReader` 之类的接口。

写满之后旧数据直接丢，不会阻塞生产者。需要背压就自己在外层做，环本身不管。

## 池化

```csharp
using var pooled = frame.ToPooledBytes();
Process(pooled.Span);

using var writer = new PooledBufferWriter(initialCapacity: 256);
writer.Write(...);
```

- `SbArrayPool`：字节数组池。`Return` 可选清零。
- `PooledBytes`：租出的句柄，`Dispose` 归还，重复释放安全。
- `PooledBufferWriter`：池化的 `IBufferWriter<byte>`，`Dispose` 归还。
- `ArrayBufferWriter<T>`：只有 `netstandard2.0` 目标需要，现代 TFM 用 BCL 的同名类型。

池化省的是分配，不是拷贝。`ToPooledBytes` 仍然是一次完整编码。

## AsyncLock

```csharp
private readonly AsyncLock _lock = new();

await using (await _lock.LockAsync(ct))
{
    // 临界区
}
```

- 可重入：同一个执行流可以再次获取。
- 释放必须 LIFO。乱序释放，或者跨上下文释放，抛 `SynchronizationLockException`。
- 每次获取有一次装箱分配。无竞争时它比 `SemaphoreSlim` 轻，但不是零成本；高频短临界区优先用 `lock`。

## ReaderWriterLockSlim 扩展

```csharp
using (_rw.EnterReadLockScope())
{
    // 读
}

using (_rw.EnterWriteLockScope())
{
    // 写
}
```

三个作用域：`EnterReadLockScope()`、`EnterWriteLockScope()`、`EnterUpgradeableReadLockScope()`，另有对应的 `TryEnter...` 变体。写法比手写 `try/finally` 短，语义和 BCL 一致，不额外加锁。

## 线程安全速查

| 场景 | 用什么 |
|---|---|
| 一个线程写、一个线程读，覆盖最旧 | `SpscRingBuffer<T>` |
| 单线程队列 + 按索引访问 | `FixedSizeRingBuffer<T>` |
| 多线程短临界区 | `lock`；单例里用 `[Singleton]` 生成的 `Locker` |
| 临界区里有 `await` | `AsyncLock` 或 `AsyncFixedSizeRingBuffer<T>` |
| 读多写少 | `ReaderWriterLockSlim` 扩展 |
| 高频编码，想少分配 | `WriteTo` + 复用缓冲，或 `ToPooledBytes` |

`BitSpan` / `ReadOnlyBitSpan` 是 `ref struct`，本身不跨线程；`BitMemory` 可以传，但并发写同一块内存仍然要自己加锁。
