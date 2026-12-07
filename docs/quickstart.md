# 快速上手

新建一个控制台项目，装包：

```bash
dotnet new console -n Demo
cd Demo
dotnet add package SbBitConverter
```

## 1. 定义结构体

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

`[SbBitConverterStruct]` 的参数是默认编码模式，调用时可以再覆盖。`[StructLayout(LayoutKind.Explicit)]` 必须自己写，生成器不会补。

## 2. 编码

```csharp
var frame = new SensorFrame { Temperature = 25, Humidity = 60 };
byte[] bytes = frame.ToByteArray();

Console.WriteLine(Convert.ToHexString(bytes));
```

输出：

```
0019003C
```

`CDAB` 对 2 字节字段等价于大端：25 → `00 19`，60 → `00 3C`。

## 3. 解码

```csharp
var restored = new SensorFrame(bytes);
Console.WriteLine($"{restored.Temperature} {restored.Humidity}");
```

```
25 60
```

缓冲长度不足 4 字节时，构造器抛 `InvalidArrayLengthException`。不想用异常就打开扩展 API，用 `TryRead`。

## 4. 换一种字节序

每次调用都能传模式，不用改特性：

```csharp
int value = 0x12345678;

var big = value.ToByteArray(BigAndSmallEndianEncodingMode.ABCD);   // 12 34 56 78
var little = value.ToByteArray(BigAndSmallEndianEncodingMode.DCBA); // 78 56 34 12

int back = big.AsSpan().ToT<int>(BigAndSmallEndianEncodingMode.ABCD);
```

四种模式的区别见 [编码模式](guide/encoding-modes.md)。

## 5. 定长数组

元素类型和数量写在特性里，字段布局由生成器排：

```csharp
[SbBitConverterArray(typeof(int), 4, BigAndSmallEndianEncodingMode.ABCD)]
public partial struct Int4 { }
```

```csharp
var v = default(Int4);
v[0] = 1;
v[1] = 2;
v[2] = 3;
v[3] = 4;

byte[] bytes = v.ToByteArray();   // 00000001 00000002 00000003 00000004
```

`Int4` 占 16 字节，`AsSpan()` 直接拿到 `Span<int>`，不复制。细节见 [数组容器](guide/array-container.md)。

## 6. 写进已有缓冲

日志、网络包这类场景通常不想每次 `new byte[]`：

```csharp
Span<byte> buffer = stackalloc byte[16];
v.WriteTo(buffer);
```

`WriteTo` 目标缓冲不足时同样抛 `InvalidArrayLengthException`。

## 下一步

- [结构体容器](guide/struct-container.md)：字段规则、生成成员、只读视图
- [数组容器](guide/array-container.md)：单锚点布局、ElementSize、内存重叠
- [扩展 API](guide/extended-api.md)：`TryRead` / `ToPooledBytes` / `View`
- [排障](troubleshooting.md)：示例编译不过、字段读出来是 0
