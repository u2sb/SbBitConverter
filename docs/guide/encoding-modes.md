# 编码模式

四种模式描述的是**目标字节布局**：低地址在前，每个字节按值的高低位排好。

以 `int` 值 `0x12345678` 为例：

| 模式 | 字节（低地址 → 高地址） | 布局 |
|---|---|---|
| `DCBA` | `78 56 34 12` | 小端 |
| `ABCD` | `12 34 56 78` | 大端 |
| `BADC` | `34 12 78 56` | 每个 2 字节单元内部交换 |
| `CDAB` | `56 78 12 34` | 2 字节单元顺序交换 |

模式按 2 字节单元定义，跟值的宽度无关。`long`、`Int128` 一样按单元切。

## 2 字节值

单个 `ushort` / `short` 只有两个字节，`BADC` 和 `CDAB` 退化成下面这样：

| 模式 | `0x0019` |
|---|---|
| `DCBA` | `19 00` |
| `ABCD` | `00 19` |
| `BADC` | `19 00` |
| `CDAB` | `00 19` |

Modbus 寄存器用 `ushort` 时，`CDAB` 就是大端，`BADC` 是小端，两者不要混用。

## 默认值

两个容器特性的 `mode` 参数默认 `DCBA`。调用时可以逐个覆盖：

```csharp
var bytes = frame.ToByteArray(BigAndSmallEndianEncodingMode.ABCD);
```

`ToByteArray` / `WriteTo` / `ReadFromBytes` / 构造器都带 `mode` 参数，默认取特性上声明的那个。

## 与机器字节序的关系

`ToByteArray`、`WriteTo`、`ReadFromBytes` 的目标布局由模式决定，换一台机器结果一样。内部做法是从本机布局出发做变换，但对你不可见。

例外是原地接口：

```csharp
Span<byte> buffer = ...;  // 内容必须是本机字节序
buffer.ApplyEndianness(mode);
span.ToT<int>(mode);      // 按模式解释，不要求本机序
```

`ApplyEndianness(mode)` 把“本机序的缓冲”转成目标模式。喂给它的缓冲如果已经是别的编码，结果没有意义。`span.ToT<T>(mode)` 则是按模式读，没有这个前提。

## 长度约束

`BADC` / `CDAB` 按 2 字节单元解释缓冲，长度必须是偶数：

```csharp
Span<byte> odd = stackalloc byte[3];
odd.ApplyEndianness(BigAndSmallEndianEncodingMode.CDAB);  // ArgumentException
```

批量接口 `ApplyEndiannessPerElement` 的规则再细一层：

- `elementSize == 1` 直接返回，所有模式都是恒等；
- `elementSize` 为 3、5、7 这类奇数，抛 `ArgumentException`；
- `elementSize` 为偶数，按元素逐个变换。

`DCBA` / `ABCD` 是整段翻转或恒等，任意长度都有定义。

## 与位序无关

编码模式只管字节顺序，不管位顺序。位视图的 `BitOrder`（`Lsb0` / `Msb0`）是另一套东西，两者互不影响。

## 选型建议

| 场景 | 常用模式 |
|---|---|
| 本机内存直读、与 `BinaryPrimitives` 默认行为一致 | `DCBA`（小端机器） |
| 网络字节序、多数协议文档 | `ABCD` |
| Modbus 寄存器高低字交换（32 位值拆两个寄存器） | `CDAB` 或 `BADC`，看设备手册 |
| 设备手册写“低字在前、字内大端” | 通常是 `DCBA` 或 `CDAB`，以抓包为准 |

拿不准时抓一帧真实数据，按上面的表反推。别猜。
