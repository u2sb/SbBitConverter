# 结构体容器

`[SbBitConverterStruct]` 适合“协议字段表已经固定，一个字段一个偏移”的场景。生成器按 `[FieldOffset]` 逐个字段读写，不做整段拷贝。

## 声明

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

四条硬性要求：

| 要求 | 不满足时 |
|---|---|
| `partial struct` | 生成器报 SBBIT0010，不生成 |
| `[StructLayout(LayoutKind.Explicit)]` | 字段报 CS0636 |
| 至少一个 `[FieldOffset]` 字段 | SBBIT0003，不生成任何成员 |
| 不与其他容器特性同时使用 | SBBIT0011 |

`record struct` 可以，`ref struct`、泛型、嵌套类型、`file` 局部类型不行。

## 字段规则

参与序列化的字段要满足两条：尺寸可静态确定，可写。

会被跳过并报 SBBIT0002 的：

- 引用类型、可空值类型
- 指针、函数指针
- `static`、`const` 字段
- `readonly` 字段
- 没有 setter 的属性

跳过不等于报错。该字段对应的字节不会被写入，解码后保持默认值。这类问题最容易被忽略，看到 SBBIT0002 就改字段。

`char` / `bool` 能编译，但报 SBBIT0001。C# 的 `char` 是 2 字节，协议表里按 C 的 `char` 写的字段会整体错位。`bool` 在 unmanaged 布局里 1 字节，P/Invoke 默认 `BOOL` 是 4 字节，也不是一回事。

自动属性（`{ get; set; }`）也能用，偏移标在后备字段上：

```csharp
[field: FieldOffset(4)] public int Pressure { get; set; }
```

直接把 `[FieldOffset]` 标在属性上无效，生成器只看字段。

## 生成的成员

| 成员 | 签名 |
|---|---|
| 构造器 | `SensorFrame(ReadOnlySpan<byte> data, mode = 特性模式)` |
| 编码 | `byte[] ToByteArray(mode = 特性模式)` |
| 编码到缓冲 | `void WriteTo(Span<byte> span, mode = 特性模式)` |
| 解码到自身 | `void ReadFromBytes(ReadOnlySpan<byte> data, mode = 特性模式)` |

四个成员都先校验长度，要求 `Unsafe.SizeOf<T>()`。不够就抛 `InvalidArrayLengthException`：

```
Invalid array length. Expected: 4, Actual: 2
```

`ToByteArray` 每次分配一个新数组。热路径上改用 `WriteTo`，配一个复用的缓冲，实测差一个数量级，见[性能](../performance.md)。

## 覆盖编码模式

特性上的模式只是默认值。每次调用都能换：

```csharp
var bytes = frame.ToByteArray(BigAndSmallEndianEncodingMode.ABCD);
var restored = new SensorFrame(bytes, BigAndSmallEndianEncodingMode.ABCD);
```

同一类型混用多个模式没问题，模式不写进类型。

## 字段重叠

显式布局本来就能重叠。生成器按 `[FieldOffset]` 原样读写，不做额外检查：

```csharp
[StructLayout(LayoutKind.Explicit)]
[SbBitConverterStruct]
public partial struct Packet
{
    [FieldOffset(0)] public uint Raw;
    [FieldOffset(0)] public ushort Low;
    [FieldOffset(2)] public ushort High;
}
```

三个字段都参与序列化，读写顺序按偏移排。重叠字段会互相覆盖，编码时后写的赢。这种写法适合协议里“一个字拆两个半字”的情况，别拿它做类型双关之外的用途。

## 自己的成员冲突

生成器要占用的名字，你自己不能再定义：`ToByteArray`、`WriteTo`、`ReadFromBytes`，以及扩展 API 打开后的 `TryRead`、`TryWriteTo`、`ToPooledBytes`、`View`、`ReadOnlyView`。重名报 SBBIT0014。

## 扩展 API

打开 `GenerateExtendedApi = true` 后多四个入口：

```csharp
[SbBitConverterStruct(BigAndSmallEndianEncodingMode.CDAB, GenerateExtendedApi = true)]
[StructLayout(LayoutKind.Explicit)]
public partial struct SensorFrame
{
    [FieldOffset(0)] public short Temperature;
    [FieldOffset(2)] public ushort Humidity;
}
```

- `static bool TryRead(ReadOnlySpan<byte>, out SensorFrame, mode)`：长度不够返回 `false`
- `bool TryWriteTo(Span<byte>, mode)`：目标缓冲不够返回 `false`
- `PooledBytes ToPooledBytes(mode)`：从池里租，`Dispose` 归还
- `View` / `ReadOnlyView`：`ref struct`，按字段名直接读写缓冲，零拷贝

`View` 的典型用法：

```csharp
if (SensorFrame.View.TryCreate(buffer, out var view))
{
    view.Temperature = 26;
    short t = view.Temperature;
}
```

`View` 的模式由 `TryCreate` 的第二个重载指定，不传就用特性默认值。它是 `ref struct`，不能跨 `await`，不能存进字段。

完整签名见[扩展 API](extended-api.md)。
