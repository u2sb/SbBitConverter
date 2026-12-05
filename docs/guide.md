# SbBitConverter 使用指南

## 快速上手

给结构体打上特性，源生成器自动补齐序列化成员：

```csharp
[SbBitConverterStruct(BigAndSmallEndianEncodingMode.BADC)]
public partial struct SensorFrame
{
  [FieldOffset(0)] public short Temperature;
  [FieldOffset(2)] public ushort Humidity;
  [FieldOffset(4)] public int Pressure;
}
```

```csharp
var frame = new SensorFrame { Temperature = 25, Humidity = 60, Pressure = 101325 };

byte[] bytes = frame.ToByteArray();          // 按特性声明的 BADC 编码
frame.WriteTo(span, BigAndSmallEndianEncodingMode.ABCD);   // 调用点可覆盖编码模式

var restored = new SensorFrame(bytes);       // 构造器读取
restored.ReadFromBytes(bytes);               // 或就地读取
```

数组容器：

```csharp
[SbBitConverterArray(typeof(float), 3, BigAndSmallEndianEncodingMode.CDAB)]
public partial struct Float3 { }

var f = new Float3(bytes);
float first = f[0];
Span<float> view = f.AsSpan();
```

## 四种编码模式

以 `int` 值 `0x12345678` 为例，字节序从低地址到高地址：

| 模式 | 字节序 | 典型场景 |
|---|---|---|
| `DCBA` | `78 56 34 12` | 本机小端（默认） |
| `ABCD` | `12 34 56 78` | 网络大端 |
| `BADC` | `56 78 12 34` | 按 `ushort` 单元前后互换 |
| `CDAB` | `34 12 78 56` | `ushort` 单元内部互换（Modbus 寄存器常见） |

`BADC` / `CDAB` 按 `ushort` 单元解释缓冲，缓冲长度必须为偶数；`DCBA` / `ABCD` 对任意长度有定义。

## 扩展 API

默认只生成核心成员。需要零拷贝视图或池化路径时打开开关：

```csharp
[SbBitConverterArray(typeof(int), 8, GenerateExtendedApi = true)]
public partial struct Int8 { }

// 打开后额外可用：
var ok = Int8.TryRead(data, out var value);     // 不抛异常的读取
var pooled = value.ToPooledBytes();             // PooledBytes：池租借、幂等释放
ref var field = ref value.View().Field0;        // 逐字段只读视图
```

## 单例

推荐用源生成器（无反射、不占继承位）：

```csharp
[Singleton]
public partial class ConfigService
{
  private ConfigService() { }

  public string Endpoint { get; } = "tcp://127.0.0.1:502";
}

var service = ConfigService.Instance;
```

`Lazy = false` 时用 holder 静态字段直接构造；`GenerateLocks = false` 可省去
`Locker` / `AsyncLocker`。旧版 `Singleton<T>` 基类已标记 `Obsolete`，仅作过渡。

## 生成器诊断

生成器在编译期给出两类提示：`Info`（照常生成，多为语义/可移植性提示）与
`Error`（不生成产物，避免不可编译或越界读写）。逐条说明见
[source-generator-diagnostics.md](source-generator-diagnostics.md)。

常见的几类触发：

- 字段类型是 `char` / `bool`（C/C++ 字段表宽度直觉陷阱，SBBIT0001）
- 元素尺寸无法推断且未指定 `ElementSize`（SBBIT0006）
- 类型不是 `partial`、是泛型 / 嵌套 / `ref struct`（SBBIT0010）
- 自带 `[StructLayout]` 但缺正的 `Size`（SBBIT0012）
- 同一类型同时标注两个容器特性（SBBIT0011）

## 环形缓冲

```csharp
var buffer = new FixedSizeRingBuffer<byte>(1024);   // 容量向上取整到 2 的幂
buffer.AddLastRange(data);                          // 写满自动覆盖最旧数据

foreach (var b in buffer) { }                       // IReadOnlyList<T>
buffer.ReadFromStream(stream);                      // byte 专用流扩展
```

并发场景用 `ConcurrentFixedSizeRingBuffer<T>`（SpinLock 包装）或
`AsyncFixedSizeRingBuffer<T>`（异步锁包装）。单生产者/单读者场景直接用
`SpscRingBuffer<T>` 可以拿到无锁的 `GetWriteSpan` / `TryPeekSpan`。

## 从旧版本迁移（0.8.x → 0.9.0）

- 位视图参数 `bool useBigEndianMode` 改为 `BitOrder` 枚举，默认语义从大端组装改为 `Lsb0`
- `ApplyEndianness` 奇长度不再对所有模式抛出：仅 `BADC` / `CDAB` 要求偶长度
- 旧版 `Sb.Extensions` 中的数组池类型已更名 `SbArrayPool`，`Return` 新增可选清零
- `AsyncLock` 重写：所有权不匹配从静默返回改为抛 `SynchronizationLockException`
- `FixedSizeRingBuffer` 改为门面实现，命名空间从 `...Buffers.RingBuffers` 扁平化为 `...Buffers`
- 诊断编号整体重排（旧 SBBIT0001–0007 作废），见诊断文档
- `Singleton<T>` 标记 `Obsolete`，新代码用 `[Singleton]`
