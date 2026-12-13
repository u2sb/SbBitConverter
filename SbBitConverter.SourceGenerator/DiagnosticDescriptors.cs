using System;
using Microsoft.CodeAnalysis;

namespace SbBitConverter.SourceGenerator;

/// <summary>生成器诊断描述符。</summary>
/// <remarks>严重级别判据：若生成，产物会不可编译或越界读写。Error（不生成）：004、006~014；Info（照常生成）：001、002、003、005、015。改级别或文案时须同步更新 <c>AnalyzerReleases.Unshipped.md</c>。</remarks>
internal static class DiagnosticDescriptors
{
  private const string Category = "SbBitConverter.SourceGenerator";

  private const string HelpLinkBase =
    "https://github.com/u2sb/SbBitConverter/blob/master/docs/reference/diagnostics.md";

  /// <summary>SBBIT0001：元素/字段类型为 <c>char</c> 或 <c>bool</c>，与 C/C++ 的字节宽度直觉冲突。</summary>
  /// <remarks>字段表若按 C/C++ 把 <c>char</c> 标为 1 字节，而 C# <c>char</c> 为 2 字节，容器会翻倍且帧长错位。bool 的 1 字节（unmanaged）与 4 字节（P-Invoke 默认）分属不同语义域，都正确。</remarks>
  public static readonly DiagnosticDescriptor ElementTypeSizeTrap = new(
    "SBBIT0001",
    "元素/字段类型可能不是协议期望的字节宽度",
    "{0} 在 C# unmanaged 布局中占 {1} 字节。{2}。"
    + "若协议字段表按 C/C++ 语义标注为 1 字节，容器尺寸会不符且后续字段偏移会**静默错位**"
    + "",
    Category,
    DiagnosticSeverity.Info,
    true,
    "C# unmanaged 布局与 C/C++ / Win32 的字段宽度约定并不一致："
    + "char 是 UTF-16 码元（2 字节）；bool 在 unmanaged 布局中 1 字节，而 Marshal/P-Invoke 默认 BOOL 为 4 字节。"
    + "定长二进制容器的元素宽度必须与协议字段表逐字节一致。",
    HelpLinkBase + "#sbbit0001");

  /// <summary>SBBIT0002：字段尺寸或可写性无法确定，该成员会被跳过，不生成任何读写语句。</summary>
  /// <remarks>被跳过的字段不会被写入任何字节（预填内容保持不变），读取后保持默认值。</remarks>
  public static readonly DiagnosticDescriptor FieldSizeUndeterminable = new(
    "SBBIT0002",
    "字段类型尺寸或可写性无法确定，该成员将被跳过",
    "成员 '{0}'（类型 '{1}'）不参与生成的读写语句：{2}。"
    + "该成员在容器里的位置不会被写入任何字节（读取后保持默认值），"
    + "请改用尺寸可静态确定、可写的 unmanaged 类型或可写自动属性",
    Category,
    DiagnosticSeverity.Info,
    true,
    "定长二进制容器的字段必须是尺寸可静态确定的 unmanaged 类型；"
    + "引用类型、nullable、指针、static/const 字段以及无 setter 的属性都无法参与逐字段布局。",
    HelpLinkBase + "#sbbit0002");

  /// <summary>
  ///   SBBIT0003：标注了 <c>[SbBitConverterStruct]</c> 但没有任何 <c>[FieldOffset]</c> 字段，
  ///   因而不会生成任何代码。
  /// </summary>
  public static readonly DiagnosticDescriptor NoFieldOffsetMembers = new(
    "SBBIT0003",
    "标注了 SbBitConverterStruct 但没有任何 FieldOffset 字段",
    "结构体 '{0}' 标注了 [SbBitConverterStruct] 但没有收集到任何 [FieldOffset] 字段，因此不会生成任何代码；"
    + "请为参与序列化的每个字段标注 [FieldOffset]",
    Category,
    DiagnosticSeverity.Info,
    true,
    "生成器按 [FieldOffset] 收集字段并据其生成逐字段读写；没有该特性时无字段可生成。",
    HelpLinkBase + "#sbbit0003");

  /// <summary>
  ///   SBBIT0004：容器特性的参数非法（Length / ElementSize / 编码模式）—— 会产出不可用的容器。
  ///   <para>此类为确定的错误，故默认 <see cref="DiagnosticSeverity.Error" />。</para>
  /// </summary>
  public static readonly DiagnosticDescriptor ArrayLengthInvalid = new(
    "SBBIT0004",
    "容器特性参数非法",
    "结构体 '{0}' 的容器特性参数非法：{1}；"
    + "Length 必须为正，ElementSize 不得为负，编码模式必须在 0..3 之间",
    Category,
    DiagnosticSeverity.Error,
    true,
    "Length <= 0 会产出零长度容器；ElementSize < 0 会在布局计算中产生负尺寸；"
    + "编码模式越界是未定义行为。",
    HelpLinkBase + "#sbbit0004");

  /// <summary>SBBIT0005：<c>decimal</c> 元素配非默认编码模式。</summary>
  /// <remarks><c>decimal</c> 的内存布局是 <c>[flags, hi, lo64]</c>，逐字节反转得到的是不合法的 decimal 位模式，不是「大端 decimal」，因此没有意义。</remarks>
  public static readonly DiagnosticDescriptor DecimalWithNonDefaultMode = new(
    "SBBIT0005",
    "decimal 元素配非默认编码模式没有意义",
    "结构体 '{0}' 的元素类型是 decimal 而编码模式为 {1}；decimal 的内部布局是 [flags, hi, lo64]，"
    + "逐字节变换得到的是不合法的 decimal 位模式，请改用默认模式（DCBA）",
    Category,
    DiagnosticSeverity.Info,
    true,
    "decimal 没有公认的字节序约定；大小端变换只对整数与浮点位模式有意义。",
    HelpLinkBase + "#sbbit0005");

  // SBBIT0006~014：尺寸语义与生成目标的合法性（全部 Error 且不生成产物）。
  // ElementSize 推断为 0 时若零诊断，[StructLayout(Size = 0)] 会被 CLR 当作未指定，
  // 容器只有单元素大小而读写按 Length 个元素推进，会导致栈缓冲区溢出（0xC0000409）。

  /// <summary>
  ///   SBBIT0006：元素尺寸无法静态确定（自定义 struct / 指针宽度），且未显式指定 <c>ElementSize</c>。
  /// </summary>
  public static readonly DiagnosticDescriptor ElementSizeUninferrable = new(
    "SBBIT0006",
    "元素尺寸无法推断，且未指定 ElementSize",
    "结构体 '{0}' 的元素类型 '{1}' 尺寸无法静态确定（{2}），而 [SbBitConverterArray] 未指定 ElementSize；"
    + "容器布局尺寸会退化为 0，而读写循环仍按 Length 个元素推进，造成**越界读写**，请显式指定 ElementSize",
    Category,
    DiagnosticSeverity.Error,
    true,
    "自定义 struct、Int128、指针宽度类型等的尺寸无法由符号静态推断；定长容器的布局尺寸必须能静态确定。",
    HelpLinkBase + "#sbbit0006");

  /// <summary>
  ///   SBBIT0007：显式 <c>ElementSize</c> 与元素的实际尺寸不一致。
  /// </summary>
  public static readonly DiagnosticDescriptor ElementSizeMismatch = new(
    "SBBIT0007",
    "ElementSize 与元素实际尺寸不一致",
    "结构体 '{0}' 的 ElementSize = {1}，而元素类型 '{2}' 的实际尺寸是 {3}；"
    + "布局尺寸按 ElementSize 计算、Span 长度按实际元素尺寸计算，二者不一致会造成**越界读写或静默截断**，"
    + "请使二者相等",
    Category,
    DiagnosticSeverity.Error,
    true,
    "容器的布局尺寸与元素视图长度必须来自同一个乘积，否则二者描述的不是同一块内存。",
    HelpLinkBase + "#sbbit0007");

  /// <summary>SBBIT0008：元素类型不能参与定长布局（引用类型 / 指针 / ref struct / 泛型参数等）。</summary>
  public static readonly DiagnosticDescriptor ElementTypeNotUnmanaged = new(
    "SBBIT0008",
    "元素类型不是可参与定长布局的 unmanaged 值类型",
    "结构体 '{0}' 的元素类型 '{1}' 无法用于定长二进制容器：{2}",
    Category,
    DiagnosticSeverity.Error,
    true,
    "元素类型必须是尺寸可静态确定的 unmanaged 值类型；"
    + "指针 / 函数指针 / ref struct 虽在部分语境下是 unmanaged，但不能作为元素（C11 的措辞修正）。",
    HelpLinkBase + "#sbbit0008");

  /// <summary>SBBIT0009：<c>Length × ElementSize</c> 溢出 <see cref="int" />，布局尺寸回绕。</summary>
  public static readonly DiagnosticDescriptor ArrayTotalSizeOverflow = new(
    "SBBIT0009",
    "Length × ElementSize 溢出",
    "结构体 '{0}' 的 Length = {1}、ElementSize = {2}，总尺寸 = {3} 字节，超出 Int32 范围；"
    + "布局尺寸会回绕（很可能变成 0）并造成**越界读写**，请减小 Length",
    Category,
    DiagnosticSeverity.Error,
    true,
    "布局尺寸在 Int32 内计算；溢出会静默回绕成一个小值或 0。检查必须在占位值解析之后、用 long 计算。",
    HelpLinkBase + "#sbbit0009");

  /// <summary>
  ///   SBBIT0010：目标类型形状不受支持（泛型 / 嵌套 / <c>ref struct</c> / 非 <c>partial</c> / <c>file</c> 局部）。
  ///   <para><c>partial record struct</c> 属于受支持形状。</para>
  /// </summary>
  public static readonly DiagnosticDescriptor TargetTypeShapeInvalid = new(
    "SBBIT0010",
    "目标类型形状不受支持",
    "结构体 '{0}' 不能作为生成目标：{1}。生成器只支持**非泛型、非嵌套、非 file 局部、非 ref struct 的 "
    + "partial struct（含 partial record struct）**；"
    + "否则会产出编译不过的代码，或（泛型 / 嵌套）一个完全无关的幽灵类型",
    Category,
    DiagnosticSeverity.Error,
    true,
    "生成的部分声明只带简单名，不带外层类型与类型参数，无法正确合并到泛型、嵌套或 file-local 类型上。",
    HelpLinkBase + "#sbbit0010");

  /// <summary>
  ///   SBBIT0011：同一类型同时标注两个容器特性 —— 两条管线各自产出同名成员。
  /// </summary>
  public static readonly DiagnosticDescriptor BothAttributesApplied = new(
    "SBBIT0011",
    "同一类型同时标注了两个容器特性",
    "结构体 '{0}' 同时标注了 [SbBitConverterArray] 与 [SbBitConverterStruct]；"
    + "两者语义互斥（按元素 / 按字段），数组侧已停止生成，请只保留其一",
    Category,
    DiagnosticSeverity.Error,
    true,
    "两个特性对应两条独立的生成管线，彼此不感知，因此需要在使用点互斥；"
    + "本诊断只由数组侧报告一次，避免同一类型重复报错。",
    HelpLinkBase + "#sbbit0011");

  /// <summary>SBBIT0012：类型自带 <c>[StructLayout]</c> 但布局契约不成立（缺 Size、Size 与元素尺寸×Length 不等，或 LayoutKind 非 Explicit）。</summary>
  /// <remarks><c>[StructLayout]</c> 是类型级特性，用户已在自身部分声明时生成器无法在另一个部分补发（会 CS0579），因此只能诊断。</remarks>
  public static readonly DiagnosticDescriptor UserStructLayoutContractInvalid = new(
    "SBBIT0012",
    "自带 StructLayout 的布局契约不成立",
    "结构体 '{0}' 自带的 [StructLayout] 布局契约不成立：{1}；"
    + "[StructLayout] 是类型级特性、生成器无法在另一个部分补发（会 CS0579 重复），"
    + "期望 Size = {2}，请修正自带特性",
    Category,
    DiagnosticSeverity.Error,
    true,
    "生成器只在用户未声明 [StructLayout] 时补发带 Size 的那个；用户一旦自己声明，尺寸与布局责任随之转移。"
    + "LayoutKind 必须是 Explicit，且 Size 必须等于 ElementSize × Length。",
    HelpLinkBase + "#sbbit0012");

  /// <summary>SBBIT0013：生成器内部错误，已按类型隔离。</summary>
  /// <remarks>transform 用 <c>Guarded</c> 包装：单个类型触发异常时只报本诊断，其余类型照常生成，不会以 CS8785 让整次生成丢失。</remarks>
  public static readonly DiagnosticDescriptor GeneratorInternalError = new(
    "SBBIT0013",
    "生成器内部错误（已隔离）",
    "生成器处理类型 '{0}' 时发生内部错误（{1}）：{2}；该类型已跳过，其余类型不受影响。"
    + "请把该输入作为最小复现提交 issue",
    Category,
    DiagnosticSeverity.Error,
    true,
    "生成器自身的缺陷不应拖垮整个项目的生成；本诊断把异常隔离在单个类型内。",
    HelpLinkBase + "#sbbit0013");

  /// <summary>
  ///   SBBIT0014：生成的成员与用户已有成员同名（会 CS0102 / CS0111 / CS0229）。
  /// </summary>
  public static readonly DiagnosticDescriptor GeneratedMemberConflict = new(
    "SBBIT0014",
    "生成成员与用户成员同名",
    "结构体 '{0}' 已声明与生成成员同名的成员：{1}；"
    + "生成的部分声明会在生成文件里产生 CS0102 / CS0111 / CS0229，因此不生成。请重命名用户成员",
    Category,
    DiagnosticSeverity.Error,
    true,
    "生成器会固定发射构造函数与 ToByteArray/WriteTo/ReadFromBytes 等成员；"
    + "同名成员无法与生成成员共存。",
    HelpLinkBase + "#sbbit0014");

  /// <summary>SBBIT0015：类型使用指针宽度类型（<c>nint</c>/<c>UIntPtr</c>）且当前编译是 <c>AnyCpu</c>。</summary>
  /// <remarks>结构体字段的尺寸发射为 <c>Unsafe.SizeOf&lt;nint&gt;()</c>，数组元素必须显式指定 <c>ElementSize</c>，产物不随宿主位数变化；该诊断只做可移植性提示。</remarks>
  public static readonly DiagnosticDescriptor PointerWidthRuntimeDetermined = new(
    "SBBIT0015",
    "指针宽度在运行期确定（AnyCpu）",
    "结构体 '{0}' 使用了指针宽度类型（nint/UIntPtr），其尺寸由运行期平台决定；"
    + "结构体字段已改为发射 Unsafe.SizeOf<nint>()、数组元素必须显式指定 ElementSize，"
    + "产物不再随构建机位数变化，但跨 32/64 位运行仍需自行确认协议宽度",
    Category,
    DiagnosticSeverity.Info,
    true,
    "AnyCpu 下 IntPtr.Size 会随宿主变化；把尺寸表达式而不是常量写进产物可保证可重现构建。",
    HelpLinkBase + "#sbbit0015");

  /// <summary>SBBIT0016：未标注容器的多字段复合类型按整块字节序变换。</summary>
  /// <remarks>
  ///   未标注 <c>[SbBitConverterStruct]</c> 的多字段 unmanaged struct 没有逐字段读写，
  ///   字节序变换会把整个结构体当作单个值整块翻转：按 ABCD 逐字段编码的数据读出后字段值互换。
  ///   目标级别 Warning，可用 NoWarn 关闭。
  /// </remarks>
  public static readonly DiagnosticDescriptor UnattributedCompositeType = new(
    "SBBIT0016",
    "未标注容器的复合类型将按整块字节序变换",
    "{0} 是未标注 [SbBitConverterStruct] 的多字段结构体；"
    + "编码时整个结构体被当作单个值整块翻转，多字段语义会静默出错"
    + "（例如按 ABCD 逐字段编码的数据读出后字段值互换）。"
    + "请为 {0} 标注 [SbBitConverterStruct] 并为字段标注 [FieldOffset]，"
    + "或为其提供 (ReadOnlySpan<byte>, mode) 构造器与实例 WriteTo",
    Category,
    DiagnosticSeverity.Warning,
    true,
    "定长容器的逐字段字节序变换依赖元素/字段类型自带逐字段读写；"
    + "未标注容器的多字段 struct 只能整块翻转，与非本机编码模式组合时字段值会互换。",
    HelpLinkBase + "#sbbit0016");
}

