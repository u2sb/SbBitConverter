# SbBitConverter API 总览

本页按目录给出公开 API 的地图与关键签名。示例中的 `mode` 泛指 `BigAndSmallEndianEncodingMode`
（`DCBA` / `ABCD` / `BADC` / `CDAB`），默认 `DCBA`。

## 包结构

| 程序集 | 内容 |
|---|---|
| `SbBitConverter` | 特性定义 + 源生成器（三层 Roslyn 分发）+ MSBuild targets |
| `Sb.Extensions`（随主包分发） | 全部运行时扩展：转换核心、Bits、Buffers、Collections、Threading、Singletons |

目标框架：`netstandard2.0` / `netstandard2.1` / `net6.0` / `net8.0` / `net10.0` / `net11.0`。

## 转换核心（`Sb.Extensions.System.SbBitConverter`）

C# 14 `extension` 成员，对任意 unmanaged `T` 可用：

```csharp
T v = default;
v.AsByteSpan();                       // 按字节解释（可写）
v.AsReadOnlyByteSpan();               // 只读视图
v.ToByteArray(mode);                  // 序列化新数组
v.WriteTo(span, mode);                // 写入已有缓冲
v.ReadFromBytes(data, mode);          // 从缓冲读取（就地换序）
v.WithEndianness(useBigEndianMode);   // 基元类型按大小端重排
v.ApplyEndianness(useBigEndianMode);  // 就地重排
```

`Span<byte>` / `ReadOnlySpan<byte>` / `byte[]` 家族：

```csharp
span.ToT<T>(mode);            // 按编码模式把缓冲解释为 T
span.ApplyEndianness(mode);   // 就地应用编码模式
data.ToT<T>(mode);            // byte[] 同样支持全套 To* / WriteTo
memory.Cast<TTo>();           // Memory<T> 零拷贝重解释元素类型
```

`ApplyEndianness` 的长度契约：`BADC` / `CDAB` 按 `ushort` 单元解释缓冲，长度必须为偶数；
`DCBA` / `ABCD` 是恒等或整段翻转，任意长度有定义。批量原语 `ApplyEndiannessPerElement` 更严：
奇数 `elementSize` 在所有模式下都抛 `ArgumentException`。

批量路径（定长容器读写由生成代码直接调用）：

```csharp
SbBitConverter.ReadBulk<T>(source, destination, elementSize, mode);
SbBitConverter.WriteBulk<T>(source, destination, elementSize, mode);
```

## 位视图（`Sb.Extensions.System`）

| 类型 | 说明 |
|---|---|
| `BitSpan` | 可写位视图，零拷贝解释 `Span<byte>`，位索引固定 LSB0 |
| `ReadOnlyBitSpan` | 只读位视图 |
| `BitMemory` | 拥有 `Memory<byte>` 的位视图，可跨 `await` |
| `BitOrder` | `Lsb0` / `Msb0`，只影响 `GetT` 等数值组装的位序解释 |
| `BitSpanExtensions` | `AsBitSpan()` / `AsBitMemory()` 零拷贝转换 |

```csharp
var bits = span.AsBitSpan();
bits[3] = true;
bits.SetAll(false);
var value = bits.GetUInt32(0, 16, BitOrder.Lsb0);
```

## 缓冲（`Sb.Extensions.System.Buffers`）

| 类型 | 说明 |
|---|---|
| `SpscRingBuffer<T>` | 单生产者/单读者、无锁、写满覆盖最旧的定容环（核心） |
| `FixedSizeRingBuffer<T>` | 线程不安全的列表式门面，实现 `IReadOnlyList<T>`；`ReadFromStream` / `WriteToStream`（byte 专用）走扩展方法 |
| `ConcurrentFixedSizeRingBuffer<T>` | SpinLock 线程安全包装 |
| `AsyncFixedSizeRingBuffer<T>` | 异步锁包装，`Lock` / `LockAsync` 返回句柄 |
| `RingBufferWriter<T>` | 环形缓冲写端（`GetSpan` / `Advance` 形态） |
| `RingBufferSpan<T>` / `RingBufferMemory<T>` | 两段式连续视图；`RingBufferMemory` 可跨 `await` 并可转 `ReadOnlySequence<T>` |
| `ArrayBufferWriter<T>` | `IBufferWriter<T>` 实现（仅 netstandard2.0 存在，现代 TFM 用 BCL 版） |
| `PooledBufferWriter` | 池化 `IBufferWriter<byte>`，`Dispose` 归还 |
| `SbArrayPool` | 字节数组池包装，`Return` 可选清零 |
| `PooledBytes` | 从池租出的缓冲句柄，`ClearOnDispose`、并发幂等释放、隐式转 `ReadOnlySpan<byte>` |

## 集合 / 线程 / 单例

| 类型 | 说明 |
|---|---|
| `CollectionExtensions` | `Deconstruct`、`IDictionary` 扩展、`ObservableCollection.AddRange` / `SetRange` 等 |
| `CollectionsMarshal` | ns2.0 下的 `ItemsView` 补齐 |
| `AsyncLock` | 可重入异步锁；释放必须 LIFO，乱序或跨上下文释放抛 `SynchronizationLockException` |
| `ReaderWriterLockSlimExtensions` | `Read` / `Write` / `UpgradeableRead` 作用域扩展 |
| `SingletonAttribute` | 标记 `partial class`，由源生成器补齐单例成员（推荐用法） |
| `Singleton<T>` | 旧版泛型单例基类，已标记 `Obsolete`，仅作过渡 |
| `FloatExtension` | `float` / `double` 的相对+绝对容差比较（`IsEquals`） |

## 源生成器

| 特性 | 目标 | 生成内容 |
|---|---|---|
| `[SbBitConverterStruct(mode)]` | `partial struct`（含 `record struct`） | 构造器、`ToByteArray`、`WriteTo`、`ReadFromBytes`、`Slice`、`AsSpan` 等 |
| `[SbBitConverterArray(elementType, length, mode)]` | 同上 | 数组容器：单锚点布局 + 批量读写路径 |
| `[Singleton]` | `partial class` | `Instance`、按需 `Locker` / `AsyncLocker` |

两个容器特性都支持 `GenerateExtendedApi = true`（默认关闭），追加
`TryRead` / `TryWriteTo` / `ToPooledBytes` 与逐字段 `View` / `ReadOnlyView` 零拷贝视图。

诊断逐条说明见 [source-generator-diagnostics.md](source-generator-diagnostics.md)。
