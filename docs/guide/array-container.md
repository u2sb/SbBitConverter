# 数组容器

`[SbBitConverterArray]` 适合“定长同类型元素，按顺序排”的场景：寄存器表、波形缓冲、颜色数组。生成器把整个容器排成一块连续内存，编码时走批量路径。

## 声明

```csharp
using Sb.Extensions.System;
using SbBitConverter.Attributes;

[SbBitConverterArray(typeof(int), 4, BigAndSmallEndianEncodingMode.ABCD)]
public partial struct Int4 { }
```

三个参数：元素类型、元素个数、默认编码模式。元素类型必须是尺寸可静态确定的 unmanaged 值类型。

普通用法不要声明字段。生成器只放一个锚点字段 `_item0`，其余元素靠 `Span` 视图访问。要做内存重叠视图时，见下面的“内存重叠”一节。

## 生成的成员

| 成员 | 签名 |
|---|---|
| 构造器 | `Int4(ReadOnlySpan<byte> data, mode = 特性模式)` |
| 编码 | `byte[] ToByteArray(mode = 特性模式)` |
| 编码到缓冲 | `void WriteTo(Span<byte> span, mode = 特性模式)` |
| 解码到自身 | `void ReadFromBytes(ReadOnlySpan<byte> data, mode = 特性模式)` |
| 长度 | `int Length`、`int Count` |
| 索引 | `ref int this[int index]` |
| 视图 | `Span<int> AsSpan()` |
| 切片 | `Span<int> Slice(int start, int length)` |

长度检查同结构体容器，不够就抛 `InvalidArrayLengthException`。

```csharp
var v = default(Int4);
v[0] = 1;
v[1] = 2;
v[2] = 3;
v[3] = 4;

byte[] bytes = v.ToByteArray();          // 16 字节
Span<int> native = v.AsSpan();           // 本机布局，零拷贝
```

`AsSpan()` 拿到的是容器自身的内存，改它等于改容器。`ToByteArray()` 才按模式编码。

## 布局

容器尺寸固定为 `Length × ElementSize`。生成器打出：

```csharp
[StructLayout(LayoutKind.Explicit, Pack = 4, Size = 16)]
partial struct Int4
{
    [FieldOffset(0)] private int _item0;
    // ...
}
```

`Length × ElementSize` 超过 `Int32` 时生成器报 SBBIT0009，不会生成一个尺寸回绕的容器。

## ElementSize

基元类型（`byte`、`short`、`int`、`float`、`double`、`Int128` 等）的尺寸生成器能自己算，不用写。

有两种情况必须显式给：

```csharp
[SbBitConverterArray(typeof(NativePoint), 64, ElementSize = 8)]
public partial struct PointBuffer { }
```

- 自定义 `struct`：生成器不展开布局，拿不到可靠尺寸
- `nint` / `IntPtr` / `UIntPtr`：宽度随位数变，`[StructLayout(Size)]` 又要求编译期常量

漏写报 SBBIT0006；写的值和实际尺寸不一致报 SBBIT0007。两个都是 Error，不生成。

自定义 struct 的尺寸生成器在编译期拿不到，SBBIT0007 拦不住声明值与真实尺寸的偏差。这类容器（含 `nint` 显式 `ElementSize`）的产物带运行期守卫：`Unsafe.SizeOf<元素>()` 与 `ElementSize` 不一致时，构造器、`WriteTo`、`ReadFromBytes`、`AsSpan` 直接抛 `InvalidOperationException`。尺寸一致时该守卫被 JIT 折叠掉，零开销。

## 元素类型的限制

| 类型 | 结果 |
|---|---|
| 任意 unmanaged 值类型 | 可用 |
| `bool`、`char` | 可用，报 SBBIT0001 提示字节宽度 |
| `decimal` | 可用，但只能用默认模式 `DCBA`，否则报 SBBIT0005 |
| 引用类型、可空类型、指针、`ref struct` | SBBIT0008，不生成 |

`decimal` 的内存布局是 `[flags, hi, lo64]`，逐字节翻转得到的是非法位模式，不是“大端 decimal”，所以没有多模式支持。

## 自己的 StructLayout

一般不写。写了就必须是 `Explicit`，并且带 `Size`：

```csharp
[StructLayout(LayoutKind.Explicit, Size = 16)]
[SbBitConverterArray(typeof(int), 4)]
public partial struct Quad { }
```

`Size` 必须等于 `Length × ElementSize`，否则报 SBBIT0012。原因是类型级特性没法在两个分部各写一半，生成器只能检查，不能补。

## 内存重叠

写了自己的 `StructLayout` 之后，可以在容器上再挂几个字段，把同一块内存按不同粒度读：

```csharp
[StructLayout(LayoutKind.Explicit, Size = 8)]
[SbBitConverterArray(typeof(short), 4)]
public partial struct LuLa
{
    [FieldOffset(0)] public int LowWord;
    [FieldOffset(4)] public int HighWord;
}
```

`LuLa` 对外仍然是 4 个 `short`，`WriteTo` 按 `short` 编码，`LowWord` / `HighWord` 只是同一块内存的另一种读法。字段偏移和总尺寸要自己保证，生成器不检查重叠。

协议里“一个 32 位值拆成两个 16 位寄存器”常用这个写法。别把它扩展到跨容器，那样尺寸会失控。

## 扩展 API

`GenerateExtendedApi = true` 追加：

- `static bool TryRead(ReadOnlySpan<byte>, out T, mode)`
- `bool TryWriteTo(Span<byte>, mode)`
- `PooledBytes ToPooledBytes(mode)`
- `View` / `ReadOnlyView`：按元素零拷贝读写，带 `Get` / `Set` / `AsNativeSpan`

```csharp
[SbBitConverterArray(typeof(int), 4, GenerateExtendedApi = true)]
public partial struct Int4 { }
```

```csharp
if (Int4.View.TryCreate(buffer, out var view))
{
    view.Set(0, 1234);
    int first = view.Get(0);
}
```

数组容器的 `View` 按元素访问，没有字段名。结构体容器的 `View` 才是按字段。完整签名见[扩展 API](extended-api.md)。
