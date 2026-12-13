# 生成器诊断

生成器有两套：位序列化用 `SBBIT` 前缀，单例用 `SBSNG`。`Error` 一律不生成产物，`Info` 照常生成。

产物长什么样见[生成产物契约](generated-code.md)。诊断的发布状态记录在 `AnalyzerReleases.Unshipped.md`。

## 按现象查

| 现象 | 看哪条 |
|---|---|
| 编译全绿，但 `ToByteArray` 不存在，调用处 CS1061 | SBBIT0010（幽灵类型）、SBBIT0003 |
| 某个字段读出来总是 0，写出去一个字节都没变 | SBBIT0002 |
| 帧长比协议表多一截，后面字段全错位 | SBBIT0001（`char` / `bool`） |
| 容器 `AsSpan()` 长度不对，或越界写崩溃 | SBBIT0006、SBBIT0007 |
| 同一个类型报了“两个特性不能同时用” | SBBIT0011 |
| 自己写了 `[StructLayout]`，报布局契约 | SBBIT0012 |
| 报 `Slice` / `Length` / `View` 重名 | SBBIT0014 |
| 单例类型报“不是 partial / 没有无参构造” | SBSNG0001、SBSNG0002 |
| 单例编译报 CS0102 / CS0108 | SBSNG0007 |
| 单例编译全绿但拿不到 `Instance`，程序集里多了一个同名类型 | SBSNG0006（`file` 局部类型）、SBSNG0004（嵌套） |
| 容器报“复合类型按整块变换” | SBBIT0016 |
| 单例 `Locker` 在 net8 及以下编译不过 | 0.9.0 已改为 `object`，升级包即可 |

<a id="sbbit0001"></a>

## SBBIT0001 — 元素或字段的字节宽度可能不对

级别：`Info`

`char` 和 `bool` 是定长容器里最常见的两个坑。

| 协议字段表 | C/C++ 直觉 | C# 实际 |
|---|---|---|
| `char` | 1 字节 | 2 字节（UTF-16 码元） |
| `bool` | 1 字节 | unmanaged 布局 1 字节；Marshal 默认 4 字节 |

生成器按 unmanaged 布局，`bool` 算 1 字节。协议表按 C 写法标 `char` 时，C# 侧要换成 `byte`。

这类错误编译器不拦。容器尺寸翻倍后，后面所有字段偏移一起错位。

改法：单字节用 `byte`，明确宽度用 `ushort` / `uint` / `ulong`。

<a id="sbbit0002"></a>

## SBBIT0002 — 字段被跳过

级别：`Info`

字段尺寸定不下来，或者写不进去，生成器跳过它。跳过的含义是**一个字节都不写**，不是写 0。预填 `0xAA` 的缓冲经 `WriteTo` 后仍然保留 `0xAA`；解码后该字段保持默认值。

会触发的形态：

- 引用类型、数组、接口、`int?`
- 指针、函数指针、`ref struct`
- `static` / `const` 字段
- `readonly` 字段
- 没有 setter 的属性
- `decimal` 等尺寸不在 `1/2/4/8` 支持集合里的类型

尺寸推断为 0 的自定义 unmanaged struct 例外：它表示“用 `Unsafe.SizeOf<T>()`”，正常生成。

改法：换成可写的定长 unmanaged 类型；自定义 struct 让它自己也标注 `[SbBitConverterStruct]`；属性用可写自动属性。

<a id="sbbit0003"></a>

## SBBIT0003 — 没有 FieldOffset 字段

级别：`Info`

标了 `[SbBitConverterStruct]`，但一个 `[FieldOffset]` 字段都没有，没有东西可生成。

改法：给参与序列化的每个字段标 `[FieldOffset(n)]`。

<a id="sbbit0004"></a>

## SBBIT0004 — 容器特性参数非法

级别：`Error`

`Length <= 0`、`ElementSize < 0`、编码模式超出 `0..3`，三种都报。

改法：`Length` 取正数；`ElementSize` 留 0 让生成器推断，或填正的字节数；模式用枚举。

<a id="sbbit0005"></a>

## SBBIT0005 — decimal 配了非默认模式

级别：`Info`

`decimal` 的内部布局是 `[flags, hi, lo64]`，`flags` 里带符号和小数位。逐字节翻转得到的是非法位模式，不是“大端 decimal”。

改法：`decimal` 只用 `DCBA`。跨端传输时，协议层先约定定点整数。

<a id="sbbit0006"></a>

## SBBIT0006 — 元素尺寸推断不出来

级别：`Error`

自定义 struct、`Int128`、`nint` 这类元素，生成器拿不到编译期尺寸。不指定 `ElementSize` 时，布局尺寸会退化成 0，读写却按 `Length` 个元素推进，结果是越界读写。

`nint` / `IntPtr` / `UIntPtr` 必须显式写 `ElementSize`：宽度运行期才定，`[StructLayout(Size)]` 又必须是编译期常量。

结构体字段不受这条影响，生成器会发射 `Unsafe.SizeOf<nint>()`。

```csharp
public struct CustomElem { public int A; public int B; }

[SbBitConverterArray(typeof(CustomElem), 3, ElementSize = 8)]
public partial struct Good { }
```

<a id="sbbit0007"></a>

## SBBIT0007 — ElementSize 与实际尺寸不一致

级别：`Error`

布局尺寸 = `ElementSize × Length`，`Span` 视图长度 = `sizeof(元素) × Length`。两个乘积不等时，两个数字描述的不是同一块内存：偏大越界写，偏小静默截断。

```csharp
[SbBitConverterArray(typeof(int), 4, ElementSize = 4)]  // ✅
[SbBitConverterArray(typeof(int), 4, ElementSize = 8)]  // ❌
```

<a id="sbbit0008"></a>

## SBBIT0008 — 元素类型不能用于定长布局

级别：`Error`

引用类型、数组、可空值类型、泛型参数都不行。指针 / 函数指针 / `ref struct` 也是 unmanaged，但不能当元素，生成代码会撞上 `where T : unmanaged` 约束。

改法：用定长值类型。字符串自己约定编码和长度。

<a id="sbbit0009"></a>

## SBBIT0009 — 总尺寸溢出

级别：`Error`

`Length × ElementSize` 超过 `Int32` 时布局尺寸回绕，后果和 SBBIT0006 一样。改小 `Length`。

<a id="sbbit0010"></a>

## SBBIT0010 — 目标类型形状不支持

级别：`Error`

只支持非泛型、非嵌套、非 `file` 局部、非 `ref struct` 的 `partial struct`（`record struct` 可以）。

| 形状 | 不拦时的后果 |
|---|---|
| 泛型 | 生成零元幽灵类型，编译零错误，用户类型拿不到成员 |
| 嵌套 | 生成命名空间级同名类型，同样是幽灵类型 |
| `ref struct` | 生成文件里 CS0306 |
| 非 `partial` | 用户文件里 CS0260 |
| `file` 局部 | 分部无法合并 |

前两类最难查：构建全绿，功能完全不存在。

<a id="sbbit0011"></a>

## SBBIT0011 — 同时标了两个容器特性

级别：`Error`

`[SbBitConverterArray]` 和 `[SbBitConverterStruct]` 互斥。同时标时数组侧报本条，结构体侧因没有 `[FieldOffset]` 报 SBBIT0003。只留一个。

<a id="sbbit0012"></a>

## SBBIT0012 — 自己的 StructLayout 不成立

级别：`Error`

生成器只在用户没写 `[StructLayout]` 时补发带 `Size` 的那个。用户写了之后，尺寸责任转移，生成器只能检查。三种失败：

1. 缺 `Size`：CLR 当作未指定，容器退化为单元素大小
2. `Size` 不等于 `ElementSize × Length`
3. `LayoutKind` 不是 `Explicit`

```csharp
[StructLayout(LayoutKind.Explicit, Size = 16)]
[SbBitConverterArray(typeof(int), 4)]
public partial struct Good { }
```

结构体容器没有这条诊断：它必须自带 `[StructLayout(LayoutKind.Explicit)]`，漏写是字段上的 CS0625 / CS0636。

<a id="sbbit0013"></a>

## SBBIT0013 — 生成器内部错误

级别：`Error`，只影响当前类型

生成器给每个类型的 transform 加了隔离。某个类型抛未预期异常时，只报本条并跳过它，同编译里的其他容器照常生成。没有隔离时，一次异常会让整批产物丢失（CS8785）。

这条只在生成器自身有缺陷时出现。提交 issue 时附上消息里的类型名和异常信息。

<a id="sbbit0014"></a>

## SBBIT0014 — 成员重名

级别：`Error`

生成器要占用的名字，用户不能再写：

- 两个容器：构造器、`ToByteArray`、`WriteTo`、`ReadFromBytes`
- 数组容器另有：`Length`、`Count`、`AsSpan`、`Slice`、`_item0`、索引器
- 扩展 API：`TryRead`、`TryWriteTo`、`ToPooledBytes`、`View`、`ReadOnlyView`

`record struct` 的位置属性也参与冲突检测。

<a id="sbbit0015"></a>

## SBBIT0015 — 指针宽度在运行期确定

级别：`Info`

类型里用了 `nint` / `IntPtr` / `UIntPtr`。

- 结构体字段：尺寸位置发射 `Unsafe.SizeOf<nint>()`，产物不随构建机位数变化
- 数组元素：必须显式写 `ElementSize`

跨 32/64 位运行时仍要自己确认协议宽度。不想看这条可以 `NoWarn`。

<a id="sbsng0001"></a>

## SBSNG0001 — 单例类型不是 partial

级别：`Error`

生成成员在另一个分部里，有一个声明缺 `partial` 就合并不了，用户侧表现为 CS0260。全部声明都补上 `partial`。

<a id="sbsng0002"></a>

## SBSNG0002 — 缺少无参实例构造器

级别：`Error`

生成器直接写 `new T()`，编译期绑定。没有无参构造器就编译不过。补一个，可见性随意，推荐 `private`。

<a id="sbsng0003"></a>

## SBSNG0003 — 单例类型是泛型

级别：`Error`

静态成员按封闭泛型分裂，`Foo<int>` 和 `Foo<string>` 各有一份 `Instance`，表达不了单一实例。改成非泛型，或给每个封闭类型分别标注。

<a id="sbsng0004"></a>

## SBSNG0004 — 单例类型是嵌套类型

级别：`Error`

生成分部要复现完整外层类型链，当前版本没实现。继续生成会得到命名空间级的幽灵类型。把类型移到命名空间层级。

<a id="sbsng0005"></a>

## SBSNG0005 — 目标不是普通 class

级别：`Error`

`struct`、`interface`、`record`、`static` 类、`abstract` 类都不行。改成普通 class，或去掉特性。

<a id="sbbit0016"></a>

## SBBIT0016 — 未标注容器的复合类型按整块变换

级别：`Warning`

未标注 `[SbBitConverterStruct]` 的多字段 unmanaged struct 没有逐字段读写，字节序变换会把整个结构体当作单个值整块翻转。典型后果：按 `ABCD` 逐字段编码的数据读出后字段值互换，编译零错误。

```csharp
public struct Point { public int X; public int Y; }   // 未标注，两个整数字段

[SbBitConverterArray(typeof(Point), 4, ElementSize = 8)]
public partial struct Points { }                       // SBBIT0016
```

改法：为 `Point` 标注 `[SbBitConverterStruct]` 并给字段标注 `[FieldOffset]`；或提供 `(ReadOnlySpan<byte>, mode)` 构造器加实例 `WriteTo`；单字段包装不受影响。

这条是 `Warning`，可以用 `NoWarn` 关闭。生成器诊断的定位信息是外部文件位置，文件内 `#pragma warning disable` 不生效，要关只能用项目级 `NoWarn`。

<a id="sbsng0006"></a>

## SBSNG0006 — 单例类型是 file 局部类型

级别：`Error`

生成的分部声明在命名空间层级，与 `file` 局部类型无法合并：编译零错误，但用户类型拿不到 `Instance`，程序集里多出一个同名幽灵类型。去掉 `file` 修饰符即可。

<a id="sbsng0007"></a>

## SBSNG0007 — 已有同名成员

级别：`Error`

`Instance`、`Locker`、`AsyncLocker` 由生成器无条件生成。类型自己或基类已经有同名成员时，会产生 CS0102 / CS0108，或者静默隐藏。

旧的 `Singleton<T>` 基类也属于这一类：它自带 `Instance`。换成 `[Singleton]` 时把基类去掉。

改法：删掉手写实现，或重命名。
