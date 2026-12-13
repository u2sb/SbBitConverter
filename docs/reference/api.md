# API 参考

按命名空间列公开类型与关键签名。用法见各篇指南，这里只保证“叫什么、在哪、默认值是什么”。

## 程序集

| 程序集 | 内容 |
|---|---|
| `SbBitConverter` | 三个特性 + 源生成器 + MSBuild targets |
| `Sb.Extensions` | 全部运行时类型，随主包分发 |

命名空间以 `Sb.Extensions.` 开头，特性在 `SbBitConverter.Attributes`。

## 编码模式

```csharp
public enum BigAndSmallEndianEncodingMode
{
    DCBA = 0,   // 小端
    ABCD = 1,   // 大端
    BADC = 2,   // 每个 2 字节单元内部交换
    CDAB = 3    // 2 字节单元顺序交换
}
```

默认 `DCBA`。字节表见[编码模式](../guide/encoding-modes.md)。

## 转换核心

`Sb.Extensions.System.SbBitConverter`，静态分部类。以下为 C# 14 extension 成员，对任意 `unmanaged T` 可用：

```csharp
Span<byte> AsByteSpan();                       // 可写字节视图
ReadOnlySpan<byte> AsReadOnlyByteSpan();       // 只读字节视图
void ReadFromBytes(ReadOnlySpan<byte> bs, BigAndSmallEndianEncodingMode mode);
byte[] ToByteArray(bool useBigEndianMode = false);
byte[] ToByteArray(BigAndSmallEndianEncodingMode mode);
void WriteTo(scoped in Span<byte> destination, BigAndSmallEndianEncodingMode mode);
```

`ToByteArray(bool)` 是旧重载：`false` = `DCBA`，`true` = `ABCD`。容器上生成了 `[Obsolete(error)]` 的同名占位把该重载挡住：对定长容器调用 `ToByteArray(true)` 直接编译报错（CS0619），不会再静默落到单值扩展。单值类型上仍然可用。

静态成员：

```csharp
BigAndSmallEndianEncodingMode NativeMode { get; }   // 小端主机为 DCBA，大端为 ABCD

void CheckLength(ReadOnlySpan<byte> data, int expectedLength);
void CheckLength(Span<byte> data, int expectedLength);
void CheckLength(byte[] data, int expectedLength);

void ReadBulk<T>(ReadOnlySpan<byte> source, Span<T> destination, int elementSize, BigAndSmallEndianEncodingMode mode);
void WriteBulk<T>(ReadOnlySpan<T> source, Span<byte> destination, int elementSize, BigAndSmallEndianEncodingMode mode);
void ApplyEndiannessPerElement(Span<byte> buffer, int elementSize, BigAndSmallEndianEncodingMode mode);
```

`NativeMode` 用于热路径短路：`ToT` / `WriteTo` / `ReadFromBytes` 在本机编码模式下直接走 `MemoryMarshal` 读写，不进转端分支。生成代码的整块快路径也用它做判断。

`CheckLength` 不足时抛 `InvalidArrayLengthException`。

## Span 与基元

`Span<byte>` / `ReadOnlySpan<byte>` / `byte[]`：

```csharp
T ToT<T>(bool useBigEndianMode = false) where T : unmanaged;
T ToT<T>(BigAndSmallEndianEncodingMode mode) where T : unmanaged;
void WriteTo<T>(ref T destination, BigAndSmallEndianEncodingMode mode) where T : unmanaged;
Span<T> AsSpan();
ReadOnlySpan<T> AsReadOnlySpan();
void ApplyEndianness(BigAndSmallEndianEncodingMode mode);
```

`AsSpan()` 返回的是**可写视图**，写入会直接改写只读源背后的存储。只在确认底层存储允许写入时使用；对字符串字面量、只读内存映射等调用会导致访问冲突。只读场景请用 `ToArray()` 或 `AsReadOnlySpan()` 拿副本。

基元类型另有便捷方法：

```csharp
short ToInt16(bool useBigEndianMode = false);
ushort ToUInt16(bool useBigEndianMode = false);
int ToInt32(bool useBigEndianMode = false);
uint ToUInt32(bool useBigEndianMode = false);
long ToInt64(bool useBigEndianMode = false);
ulong ToUInt64(bool useBigEndianMode = false);
float ToSingle(bool useBigEndianMode = false);
double ToDouble(bool useBigEndianMode = false);
Int128 ToInt128(bool useBigEndianMode = false);
UInt128 ToUInt128(bool useBigEndianMode = false);
```

基元上的 `WithEndianness(bool)` / `ApplyEndianness(bool)` 只对 `byte` / `sbyte` / `short` / `ushort` / `int` / `uint` / `long` / `ulong` / `float` / `double` / `Half` / `Int128` / `UInt128` 定义，泛型块里没有。`ToByteArray` / `WriteTo` 的泛型版本在 `T` 上可用。

`Memory<T>.Cast<TTo>()` 做零拷贝元素类型重解释。

## 位视图

`Sb.Extensions.System`：

| 类型 | 说明 |
|---|---|
| `BitSpan` | `Span<byte>` 上的可写位视图，`ref struct`，LSB0 |
| `ReadOnlyBitSpan` | 只读位视图 |
| `BitMemory` | `Memory<byte>` 上的位视图，可跨 `await` |
| `BitOrder` | `Lsb0` / `Msb0`，只影响数值组装 |
| `BitSpanExtensions` | `AsBitSpan()`、`AsBitMemory()` |

## 缓冲

`Sb.Extensions.System.Buffers`：

| 类型 | 说明 |
|---|---|
| `SpscRingBuffer<T>` | 单生产者 / 单读者，无锁，定容，写满覆盖最旧 |
| `FixedSizeRingBuffer<T>` | 线程不安全的列表式门面，实现 `IReadOnlyList<T>` |
| `ConcurrentFixedSizeRingBuffer<T>` | `SpinLock` 包装 |
| `AsyncFixedSizeRingBuffer<T>` | 异步锁包装，`Lock()` / `LockAsync()` 返回句柄 |
| `RingBufferWriter<T>` | 写端，`GetSpan` / `Advance` |
| `RingBufferSpan<T>` / `RingBufferMemory<T>` | 两段式连续视图 |
| `SbArrayPool` | 字节数组池，`Return` 可选清零 |
| `PooledBufferWriter` | 池化 `IBufferWriter<byte>` |
| `ArrayBufferWriter<T>` | 仅 `netstandard2.0` 需要 |
| `PooledBytes` | 池化句柄，`Dispose` 归还 |

`FixedSizeRingBuffer<byte>` 的 `ReadFromStream` / `WriteToStream` 是扩展方法，仅 byte。

## 线程与单例

| 类型 | 说明 |
|---|---|
| `AsyncLock` | 可重入异步锁，释放须 LIFO；每次获取一次装箱分配 |
| `ReaderWriterLockSlimExtensions` | `EnterReadLockScope()` / `EnterWriteLockScope()` / `EnterUpgradeableReadLockScope()` 作用域 |
| `SingletonAttribute` | `Sb.Extensions.Singletons`；`Lazy = true`、`GenerateLocks = true` |
| `Singleton<T>` | 旧版基类，`[Obsolete]` |
| `FloatExtension` | `float` / `double` 的容差比较 `IsEquals` |

## 集合扩展

`Sb.Extensions.System.Collections.Generic`：

- `CollectionExtensions`：`Deconstruct`、`IDictionary` 扩展、`ObservableCollection.AddRange` / `SetRange`
- `CollectionsMarshal`：`#if !NET7_0_OR_GREATER` 时补齐，`ItemsView` 等
- `QueueExtensions` / `StackExtensions`
- `StringExtension`

`IReadOnlySet<T>` 在旧 TFM 上由本库提供。

## 特性

```csharp
[SbBitConverterStruct(BigAndSmallEndianEncodingMode mode = DCBA)]
[SbBitConverterArray(Type elementType, int length, BigAndSmallEndianEncodingMode mode = DCBA)]
```

两个特性的 `GenerateExtendedApi` 默认 `false`。`SbBitConverterArray` 另有 `ElementSize`，默认 `0`（推断）。

`[Singleton(Lazy = true, GenerateLocks = true)]`。

生成成员清单见[生成产物契约](generated-code.md)。

## 异常

| 类型 | 抛出点 |
|---|---|
| `InvalidArrayLengthException` | `CheckLength`，容器构造器 / `WriteTo` / `ReadFromBytes` |
| `ArgumentException` | 奇数 `elementSize`、目标 Span 过短 |
| `ArgumentOutOfRangeException` | 视图下标越界、编码模式非法 |
| `InvalidOperationException` | 生成容器的运行期守卫：元素实际尺寸与 `ElementSize` 配置不一致 |
| `SynchronizationLockException` | `AsyncLock` 乱序或跨上下文释放 |
| `TypeInitializationException` | `[Singleton(Lazy = false)]` 构造失败后 |

## 目标框架

`netstandard2.0`、`netstandard2.1`、`net6.0`、`net8.0`、`net10.0`、`net11.0`。

| 差异 | 条件 |
|---|---|
| `ArrayBufferWriter<T>` 本库版本 | 仅 `netstandard2.0` |
| `CollectionsMarshal` 补齐 | `!NET7_0_OR_GREATER` |
| `[Singleton]` 的 `Locker` 类型 | net9.0+ 为 `System.Threading.Lock`，以下为 `object` |
