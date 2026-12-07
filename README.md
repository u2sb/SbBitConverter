# SbBitConverter

按指定字节序读写 struct。打上特性，编译期生成 `ToByteArray` / `WriteTo` / `ReadFromBytes`，运行时不做反射。

[NuGet](https://www.nuget.org/packages/SbBitConverter/)　|　[快速上手](https://github.com/u2sb/SbBitConverter/blob/master/docs/quickstart.md)　|　[API](https://github.com/u2sb/SbBitConverter/blob/master/docs/reference/api.md)　|　[诊断](https://github.com/u2sb/SbBitConverter/blob/master/docs/reference/diagnostics.md)　|　[性能](https://github.com/u2sb/SbBitConverter/blob/master/docs/performance.md)

## 安装

```bash
dotnet add package SbBitConverter
```

## 最小示例

```csharp
using System.Runtime.InteropServices;
using Sb.Extensions.System;
using SbBitConverter.Attributes;

[SbBitConverterStruct(BigAndSmallEndianEncodingMode.CDAB)]
[StructLayout(LayoutKind.Explicit)]
public partial struct SensorFrame
{
    [FieldOffset(0)] public short Temperature;
    [FieldOffset(2)] public ushort Humidity;
}
```

三个前提，缺一个就停在编译错误：

- `partial struct`
- `[StructLayout(LayoutKind.Explicit)]`
- 参与序列化的字段标 `[FieldOffset]`

漏掉第二个，字段上报 CS0636。生成器只给数组容器补 `[StructLayout]`，结构体容器不补。

```csharp
var frame = new SensorFrame { Temperature = 25, Humidity = 60 };

byte[] bytes = frame.ToByteArray();   // 00 19 00 3C
var restored = new SensorFrame(bytes);
```

`SensorFrame` 占 4 字节。`CDAB` 下两个 2 字节字段都按大端写入。

## 包里有什么

| 能力 | 入口 |
|---|---|
| 结构体容器 | `[SbBitConverterStruct]`，逐字段布局 |
| 数组容器 | `[SbBitConverterArray]`，单锚点 + 批量读写 |
| 基元与 Span 转换 | `ToByteArray` / `ToT<T>` / `ApplyEndianness` |
| 位视图 | `BitSpan` / `ReadOnlyBitSpan` / `BitMemory` |
| 缓冲 | `SpscRingBuffer<T>` / 环形缓冲族 / `PooledBytes` |
| 单例 | `[Singleton]` |
| 异步锁 | `AsyncLock` |

`Sb.Extensions` 随本包分发，不需要单独安装。

## 目标框架

`netstandard2.0` / `netstandard2.1` / `net6.0` / `net8.0` / `net10.0` / `net11.0`

源生成器按宿主 Roslyn 版本自动选择，分 5.12 / 4.8 / 4.3 三层。低于 4.3 时生成器被禁用，构建报 `SBBITCONVERTER0001`。

## 性能

i5-12400、.NET 10、Release、单线程，5 轮中位数：

| 操作 | 平均耗时 | 分配 |
|---|---|---|
| 4 字节结构体 `ToByteArray` | 4 ns | 32 B |
| 4 字节结构体 `WriteTo` | 1 ns | 0 |
| 4 字节结构体 `new (bytes)` | 1.6 ns | 0 |
| 16 字节数组容器 `ToByteArray` | 35 ns | 40 B |
| 16 字节数组容器 `WriteTo` | 1.4 ns | 0 |

完整表格、测试代码与复现命令见 [performance.md](https://github.com/u2sb/SbBitConverter/blob/master/docs/performance.md)。

## 状态

项目仍在开发中，接口可能调整。0.8.x → 0.9.0 含破坏性变更，迁移清单见 [0.8-to-0.9.md](https://github.com/u2sb/SbBitConverter/blob/master/docs/migration/0.8-to-0.9.md)。

License: Apache-2.0
