# SbBitConverter.SourceGenerator 诊断说明

本页是各条生成器诊断的 `helpLinkUri` 目标，逐条说明触发条件与修改方法。

> 关于锚点：每个诊断小节前都有显式 `<a id="sbbitNNN"></a>`（位序列化）/ `<a id="sbsngNNN"></a>`（单例）。
> `helpLinkUri` 指向 `#sbbitNNN` / `#sbsngNNN` 这样的短片段，而小节标题是
> `## SBBIT0001 — 元素类型…`，其自动锚点是 `#sbbit0001--元素类型…`（含中文与双连字符），
> 两者并不相同，且不同 Markdown 渲染器（GitHub / Gitee）对 em dash 与中文的处理也不一致。
> 因此须保留显式锚点；改动小节标题时不要删掉它，否则 IDE 里的「查看帮助」会跳到页面顶部。

位序列化生成器 ID 前缀为 `SBBIT`，单例生成器（`[Singleton]`）前缀为 `SBSNG`。诊断的发布状态与严重级别记录在
`SbBitConverter.SourceGenerator/Abstractions/AnalyzerReleases.Unshipped.md`。

> 严重级别策略：判据统一为「若生成，产物会不可编译或越界读写」。
>
> - `Error`（不生成产物）：`SBBIT0004`、`SBBIT0006` ~ `SBBIT0014`；`SBSNG0001` ~ `SBSNG0005`、`SBSNG0007`（单例生成器全部 Error）。
> - `Info`（照常生成）：`SBBIT0001`、`002`、`003`、`005`、`015` —— 语义 / 可移植性提示。
>
> `002` 的目标级别是 `Warning`（见 `AnalyzerReleases` 的 Notes）；当前发布级别为 `Info`，以免下游
> `TreatWarningsAsErrors` 直接报错。

---

<a id="sbbit0001"></a>

## SBBIT0001 — 元素类型可能不是协议期望的字节宽度

级别：`Info`（目标 `Warning`）

覆盖范围：数组元素与结构体字段两侧都判；字段表里宽度写错同样会触发本诊断。

定长二进制容器的元素宽度必须与协议字段表逐字节一致。C# 的两个类型常与 C/C++ 直觉不符：

| 协议字段表写法   | C/C++ 直觉 | C# 实际                                     | 后果               |
|------------------|------------|---------------------------------------------|--------------------|
| `char`（1 字节） | 1 字节     | 2 字节（UTF-16 码元）                       | 容器尺寸翻倍       |
| `bool`（1 字节） | 1 字节     | 1 字节（unmanaged）／4 字节（Marshal 默认） | 布局断言与实际不符 |

> 关于 `bool` 的两个数字：「1 字节」是 unmanaged / `Unsafe.SizeOf` 语义（生成器按此布局）；
> 「4 字节」是 Marshal / P-Invoke 默认 `UnmanagedType.Bool`（Win32 `BOOL`）语义。
> 两者分属不同语义域，都正确；本生成器只使用 unmanaged 语义。与 native 互操作时另按 4 字节 `BOOL` 处理。
> 生成器的 bool 尺寸固定为 1 字节，改成 4 会引入越界。

改法：用显式定长类型 `byte`（单字节）、`ushort`/`short`、`uint`/`int`、`ulong`/`long`。

协议字段表标为 `char`（1 字节）而实现写成 `[SbBitConverterArray(typeof(char), 4)]` 时，生成器产出 8 字节容器：
帧内 3 个 padding 各多 4 字节，帧长从 1068 变成 1080，其后所有字段偏移全部错位，而编译器不报任何警告。

```csharp
// ❌ 若协议标注为 1 字节，这里会是 2 字节/元素
[SbBitConverterArray(typeof(char), 4)]
public partial struct Bad { }

// ✅ 显式定长
[SbBitConverterArray(typeof(byte), 4)]
public partial struct Good { }
```

---

<a id="sbbit0002"></a>

## SBBIT0002 — 字段类型尺寸或可写性无法确定，该成员将被跳过

级别：`Info`（目标 `Warning`）

`[SbBitConverterStruct]` 的字段必须是尺寸可静态确定、可写的 unmanaged 类型。
命中本诊断的成员不会生成任何读写语句：它在容器中的那段字节不会被写入任何字节
（`ToByteArray` 的新缓冲保持 `0`；从字节读入时该成员保持默认值），而不是「显式写 0」。

触发形态：

- 非 unmanaged 类型：引用类型、数组、接口、`int?` 等 nullable 值类型；
- 尺寸不在 `1/2/4/8` 支持集合内，例如 `decimal`（16 字节）；
- 指针 / 函数指针 / `ref struct`；
- `static` / `const` 字段；
- 没有可写 setter 的属性（`{ get; }`）。

尺寸为 `0` 的自定义 unmanaged struct 是合法的：表示「用 `Unsafe.SizeOf<T>()`」，会正常生成代码。

改法：改用定长 unmanaged 类型；需要保留自定义 struct 时，为其标注
`[SbBitConverterStruct]` 并由其自身生成读写。属性请使用可写自动属性（`{ get; set; }` 或构造函数内可赋值的
`{ get; init; }`）。

> SBBIT0002 的语义是「跳过」而不是「写 0」：被 002 报出的字段一个字节都不写
> （预填 `0xAA` 的缓冲经 `WriteTo` 后仍为 `0xAA`）。生成 `this.X = default` 的是
> 尺寸 0 分支，而该分支不报 002。

---

<a id="sbbit0003"></a>

## SBBIT0003 — 标注了 SbBitConverterStruct 但没有任何 FieldOffset 字段

级别：`Info`（目标 `Warning`）

生成器按 `[FieldOffset]` 收集字段并据其生成逐字段读写。若一个字段都没有，
则不会生成任何代码，通常意味着漏标了 `[FieldOffset]`，或误以为自动布局会被采用。

改法：为参与序列化的每个字段标注 `[FieldOffset(n)]`（生成器与协议帧场景都要求显式布局）。

---

<a id="sbbit0004"></a>

## SBBIT0004 — 容器特性参数非法

级别：`Error`

覆盖三类确定的非法输入：`Length <= 0` 会产出零长度容器；`ElementSize < 0` 会在布局计算中产生负尺寸；
编码模式超出 `0..3`（`DCBA/ABCD/BADC/CDAB`）属于未定义行为。三者都会产出不可用的类型，因此报错且不生成代码。

改法：`Length` 必须为正；`ElementSize` 留 `0`（自动推断）或填正的字节数；编码模式使用枚举值。

---

<a id="sbbit0005"></a>

## SBBIT0005 — decimal 元素配非默认编码模式没有意义

级别：`Info`（目标 `Warning`）

`decimal` 在 .NET 中的内存布局是 `[flags(4), hi(4), lo64(8)]`，其中 `flags` 承载符号与
小数位数（scale）。逐字节反转得到的是一个不合法的 decimal 位模式，而不是「大端 decimal」。

实测（`1.5m`）：DCBA 输出 `00 00 01 00 | 00 00 00 00 | 0F 00 00 00 00 00 00 00`（`flags` 中含 scale=1），
`DCBA`（恒等）与往返均正常，但 `ABCD`/`BADC`/`CDAB` 对 `decimal` 属于误用。

改法：`decimal` 元素只使用默认模式（`DCBA`）；需要跨端传输时，先在协议层约定
定点整数（如「值 × 10^scale」为 `int`/`long`）再序列化。

---

# 尺寸语义与生成目标：`SBBIT0006` ~ `SBBIT0014`

> 这一组全部是 `Error`，且一律不生成产物。它们的共同后果不是「告警一下还能用」，而是
> 越界读写或完全无效的产物 —— 报 `Warning` 会被忽略，因此不采用「先生成、再警告」的策略。
>
> 具体形态：`ElementSize` 推断为 `0` 时零诊断，而 `[StructLayout(Size = 0)]` 会被 CLR
> 当作「未指定」，于是容器实际只有单个元素的大小，代码却按 `Length` 个元素推进。
> 实测 `AsSpan()` 的越界写会触发 `0xC0000409`（`STATUS_STACK_BUFFER_OVERRUN`，栈缓冲区溢出）。

<a id="sbbit0006"></a>

## SBBIT0006 — 元素尺寸无法推断，且未指定 ElementSize

级别：`Error`（不生成产物）

自定义 `struct`、`Int128`/`UInt128` 等类型的尺寸无法由符号推断。此时布局尺寸退化为 `0`，
而读写循环仍按 `Length` 个元素推进，结果是越界读写。

指针宽度类型（`nint` / `IntPtr` / `UIntPtr`）必须显式给出 `ElementSize`：指针宽度在运行期才确定，
`[StructLayout(Size = …)]` 又必须是编译期常量，二者无法自动兼得。结构体字段则不需要这份声明，
生成器会发射 `Unsafe.SizeOf<nint>()` 表达式，产物不随构建机位数变化。

```csharp
public struct CustomElem { public int A; public int B; }

// ❌ ElementSize 推断为 0 → [StructLayout(Size = 0)]
[SbBitConverterArray(typeof(CustomElem), 3)]
public partial struct Bad { }

// ✅ 显式给出元素字节数
[SbBitConverterArray(typeof(CustomElem), 3, ElementSize = 8)]
public partial struct Good { }
```

<a id="sbbit0007"></a>

## SBBIT0007 — ElementSize 与元素实际尺寸不一致

级别：`Error`（不生成产物）

容器的布局尺寸按 `ElementSize × Length` 计算，而 `AsSpan()` / `CreateSpan` 的元素视图长度按
`sizeof(元素) × Length` 计算。两个乘积一旦不同，二者描述的不是同一块内存：
`ElementSize` 偏大则越界写，偏小则静默截断（多出来的字节永不被消费）。

```csharp
// ❌ 布局 4×8 = 32 字节，但 Span<int> 只有 4×4 = 16 字节
[SbBitConverterArray(typeof(int), 4, ElementSize = 8)]
public partial struct Bad { }

// ✅
[SbBitConverterArray(typeof(int), 4, ElementSize = 4)]
public partial struct Good { }
```

<a id="sbbit0008"></a>

## SBBIT0008 — 元素类型不是可参与定长布局的 unmanaged 值类型

级别：`Error`（不生成产物）

元素必须是尺寸可静态确定的 unmanaged 值类型。引用类型、数组、`int?` 等 nullable 值类型、泛型类型参数都不行；
指针 / 函数指针 / `ref struct` 虽然部分场景下是 unmanaged，但也不能作为元素 ——
它们会让生成的代码违反 `where T : unmanaged` 约束（CS8377 报在生成文件内部，极难定位）。
本诊断区分「不是 unmanaged」与「unmanaged 但不能作元素」两种原因。

```csharp
// ❌
[SbBitConverterArray(typeof(string), 4)]
public partial struct Bad { }

// ✅ 用定长值类型；字符串请自行约定编码与长度
[SbBitConverterArray(typeof(byte), 16)]
public partial struct Good { }
```

<a id="sbbit0009"></a>

## SBBIT0009 — Length × ElementSize 溢出

级别：`Error`（不生成产物）

布局尺寸在 `Int32` 内计算。溢出会静默回绕成一个小值或 `0`，后果与 `SBBIT0006` 完全相同。

```csharp
// ❌ 4 × 2^30 = 2^32 → 回绕为 0
[SbBitConverterArray(typeof(int), 1073741824)]
public partial struct Bad { }
```

<a id="sbbit0010"></a>

## SBBIT0010 — 目标类型形状不受支持

级别：`Error`（不生成产物）

生成器发射的部分声明只带简单名，不带外层类型与类型参数，因此只支持非泛型、非嵌套、非 `file` 局部、
非 `ref struct` 的 `partial struct`（含 `partial record struct`）：

| 形状                | 不加防护时的后果                                                              |
|---------------------|-------------------------------------------------------------------------------|
| 泛型 `Generic<T>`   | 生成另一个零元 `Generic` 类型 —— 幽灵类型：零编译错误，用户类型永远拿不到成员 |
| 嵌套 `Outer.Nested` | 生成命名空间级的 `Nested` —— 同样是幽灵类型                                   |
| `ref struct`        | 不能作为泛型参数，错误落在生成文件里（CS0306）                                |
| 非 `partial`        | 部分声明无法合并，错误落在用户文件里（CS0260）                                |
| `file` 局部类型     | 生成的部分声明无法与 file-local 类型合并                                      |

前两类是最难排查的失败形态：构建全绿，功能完全不存在。

> `record struct` 受支持：两条管线的语法谓词都放行
> `RecordDeclarationSyntax { ClassOrStructKeyword: struct }`，生成的部分声明带 `record` 关键字以正常合并。
> 生成成员与 record 自动生成的 `Equals` / `ToString` / 位置属性互不冲突。

<a id="sbbit0011"></a>

## SBBIT0011 — 同一类型同时标注两个容器特性

级别：`Error`（不生成产物）

`[SbBitConverterArray]`（按元素）与 `[SbBitConverterStruct]`（按字段）语义互斥，
对应两条彼此不感知的生成管线。同时标注时数组侧停止生成并报本诊断（结构体侧会因无 `[FieldOffset]` 报
`SBBIT0003`）；不会产出重复成员。二者只保留其一。

<a id="sbbit0012"></a>

## SBBIT0012 — 自带 StructLayout 的布局契约不成立

级别：`Error`（不生成产物）

生成器只在用户未声明 `[StructLayout]` 时补发带 `Size` 的那个。用户自己声明后，
尺寸与布局责任随之转移；而 `[StructLayout]` 是类型级特性，生成器无法在另一个部分补发一个带 `Size` 的
（会 CS0579「重复的特性」），只能诊断。本诊断覆盖三种契约失败：

1. 缺 `Size`：CLR 视为「未指定」，容器退化到单个元素大小，越界读写；
2. `Size` 不等：`Size` 必须等于 `ElementSize × Length`（消息会同时给出声明值与期望值）；
3. `LayoutKind` 非 `Explicit`：`[FieldOffset]` 只能用于 Explicit 布局，否则生成文件报 CS0636。

```csharp
// ❌ 容器实际只有 4 字节，而读写按 4×4 = 16 字节推进
[StructLayout(LayoutKind.Explicit)]
[SbBitConverterArray(typeof(int), 4)]
public partial struct Bad { }

// ✅
[StructLayout(LayoutKind.Explicit, Size = 16)]
[SbBitConverterArray(typeof(int), 4)]
public partial struct Good { }
```

> 结构体管线的契约：`[SbBitConverterStruct]` 的目标类型必须自带
> `[StructLayout(LayoutKind.Explicit)]`。生成器从不为结构体补发 `[StructLayout]`（类型级特性无法跨部分重复），
> 漏写时会得到用户字段上的 CS0625 / CS0636，而不是本诊断。结构体侧不检查 `Size`（尺寸由各 `[FieldOffset]` 与字段
> 布局决定，并由 `Unsafe.SizeOf<T>()` 使用），但 `LayoutKind` 仍必须是 `Explicit`。

<a id="sbbit0013"></a>

## SBBIT0013 — 生成器内部错误（已隔离）

级别：`Error`（仅该类型不生成）

生成器的 transform 用 `Guarded` 包装：处理某个类型时发生未预期异常，只报本诊断并跳过该类型，
其余类型照常生成。没有这层隔离时，这类异常会以 CS8785 的形式让整次生成全部丢失（一个缺参数的
`[FieldOffset]` 就会让同编译里完全正常的容器也 0 产物）。

本诊断只在生成器自身缺陷时触发；请把消息里的类型名与异常信息作为最小复现提交缺陷报告。
若同项目另见 `CS7036` / `CS0625` 等用户侧错误，先修用户代码即可让本诊断消失。

<a id="sbbit0014"></a>

## SBBIT0014 — 生成成员与用户成员同名

级别：`Error`（不生成产物）

生成器会固定发射构造函数与 `ToByteArray` / `WriteTo` / `ReadFromBytes`（非 readonly 容器）等成员；
数组容器还发射 `Length` / `Count` / `AsSpan` / `Slice` / `_item0` / 索引器；开启
`GenerateExtendedApi` 时另发射 `TryRead` / `TryWriteTo` / `ToPooledBytes` / `View` / `ReadOnlyView`。
用户已声明同名成员时会在生成文件里产生 CS0102 / CS0111 / CS0229，因此不生成并列出冲突名。

改法：重命名用户成员。`record struct` 的位置属性（如 `record struct R(int Length)`）
同样参与冲突检测。

<a id="sbbit0015"></a>

## SBBIT0015 — 指针宽度在运行期确定（AnyCpu）

级别：`Info`（照常生成）

类型使用了指针宽度类型（`nint` / `IntPtr` / `UIntPtr`）：

- 结构体字段：尺寸位置发射 `Unsafe.SizeOf<nint>()` 表达式（而不是构建机上的 4/8 常量），产物可重现；
- 数组元素：必须显式指定 `ElementSize`（否则 `SBBIT0006`），声明值即编译期常量。

因此产物不随构建机位数变化。跨 32/64 位运行时仍须自行确认协议宽度；`AnyCpu` 编译下发本提示。
若不需要该提示，可在下游用 `NoWarn` 关闭。

---

# 生成产物契约

- 文件头：`// <auto-generated/>` + `#nullable disable` + `#pragma warning disable CS1591`，文件尾
  `#pragma warning restore CS1591`。
- `readonly` 容器：不发射 `ReadFromBytes`（与数组侧同策略）；`readonly struct` 的只读字段只在构造函数中赋值。
  需要改写时请用可写容器。
- `Slice(start, length)` 与 `Span.Slice` 语义一致：`Slice(Length, 0)` 返回空切片；越界时
  `ParamName` 指向真正失败的参数（`start` / `length`），而不是恒为 `start`。
- 属性字段（`[field: FieldOffset]`）：`ReadFromBytes` 先读入局部临时值再赋值给属性，避免把属性当
  `ref` 接收者（CS0206）；`{ get; init; }` 只能在构造函数中赋值，故不参与 `ReadFromBytes`。

---

# 单例生成器诊断：SBSNG0001 ~ SBSNG0007

`SingletonGenerator`（`[Singleton]`）只有两种结果：合法则生成，不合法则 `Error` 且不生成任何产物。
单例语义（`Instance` 唯一、线程安全）无法「尽力而为」，否则生成代码要么编译不过、要么产出语义错误的单例。

生成产物契约：首行 `// <auto-generated/>`；仅 C# 7.3 语法（消费方 LangVersion 未知）；
`Instance` 使用嵌套 holder + `Lazy<T>`（或 `Lazy = false` 时的 holder 静态字段）；
`Locker` / `AsyncLocker` 每实例只分配一次；`sealed` 类型上锁成员为 `private`（避免 CS0628），否则为 `protected`。

> `SBSNG0006` 不单独存在：基类链不作为独立诊断——`Singleton<T>` 基类标记 `[Obsolete]`，`[Singleton]` 允许任意基类；
> 沿用该基类会因 `Instance` / `Locker` / `AsyncLocker` 与生成成员同名而命中 `SBSNG0007`
> （把类型改为带 `[Singleton]` 的 partial class）。

<a id="sbsng0001"></a>

## SBSNG0001 — 目标类型不是 partial

级别：`Error`（不生成产物）

生成成员位于同一类型的另一个分部；至少有一个声明缺少 `partial` 时编译器无法合并，用户侧表现为 CS0260。
改法：为所有分部声明补 `partial`。

<a id="sbsng0002"></a>

## SBSNG0002 — 类型缺少无参实例构造器

级别：`Error`（不生成产物）

生成器在分部内直接写 `new T()`（编译期绑定，替代反射）；没有无参实例构造器时生成代码无法编译。
改法：补一个任意可见性（推荐 `private`）的无参实例构造器。

<a id="sbsng0003"></a>

## SBSNG0003 — 目标类型是泛型

级别：`Error`（不生成产物）

静态成员按封闭泛型分裂（`Foo<int>` 与 `Foo<string>` 各自拥有独立 `Instance`），无法表达单一全局实例。
改法：改为非泛型类型，或为每个封闭类型分别标注。

<a id="sbsng0004"></a>

## SBSNG0004 — 目标类型是嵌套类型

级别：`Error`（不生成产物）

生成分部需要完整复现外层类型链；v1 生成器未实现该形态，继续生成会得到命名空间层级的「幽灵类型」
（编译零错误、用户类型拿不到成员）。改法：把单例类型移到命名空间层级（或改为顶层 partial class）。

<a id="sbsng0005"></a>

## SBSNG0005 — 目标不是普通 class

级别：`Error`（不生成产物）

`[Singleton]` 只支持非 `static`、非 `abstract` 的普通 `class`；`struct` / `interface` / `record` / 静态类 / 抽象类
都会命中本诊断（谓词刻意放宽，避免误标后静默不生成）。改法：改为普通 class，或移除特性。

<a id="sbsng0007"></a>

## SBSNG0007 — 已存在与生成成员同名的成员

级别：`Error`（不生成产物）

生成器无条件生成 `Instance` / `Locker` / `AsyncLocker`；类型自身或基类已有同名成员会产生 CS0102 / CS0108
或静默隐藏。诊断消息会列出冲突成员名。改法：删除手写实现，或重命名后再标注 `[Singleton]`。
