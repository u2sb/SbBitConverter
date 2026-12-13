using System;
using Microsoft.CodeAnalysis;

namespace SbBitConverter.SourceGenerator;

/// <summary><c>[Singleton]</c> 源生成器的诊断描述符（SBSNG0001~005、SBSNG0007）。</summary>
/// <remarks>与 <see cref="DiagnosticDescriptors" /> 独立，六条全为 Error 且不生成产物。新增或修改诊断时必须同步 <c>Abstractions/AnalyzerReleases.Unshipped.md</c>（RS2008）。</remarks>
internal static class SingletonDiagnosticDescriptors
{
  private const string Category = "SbBitConverter.SourceGenerator";

  private const string HelpLinkBase =
    "https://github.com/u2sb/SbBitConverter/blob/master/docs/reference/diagnostics.md";

  /// <summary>SBSNG0001：目标类型不是 <c>partial</c>。</summary>
  /// <remarks><c>Instance</c> 与锁成员位于同一类型的另一个分部；非 partial 时编译器无法合并，用户会在自己的文件里看到 CS0260，且拿不到任何单例成员。</remarks>
  public static readonly DiagnosticDescriptor TypeMustBePartial = new(
    "SBSNG0001",
    "单例类型必须声明为 partial",
    "类型 '{0}' 标注了 [Singleton] 但不是 partial（至少有一个分部声明缺少 partial 修饰符）；"
    + "生成的 Instance/Locker/AsyncLocker 位于同一类型的另一个分部，非 partial 时无法合并（CS0260），请为所有声明补上 partial",
    Category,
    DiagnosticSeverity.Error,
    true,
    "源生成器只能通过 partial 分部把成员并入用户类型；非 partial 时生成代码会成为另一个同名类型。",
    HelpLinkBase + "#sbsng0001");

  /// <summary>SBSNG0002：类型没有无参实例构造器。</summary>
  /// <remarks>生成器直接写 <c>new T()</c>（编译期绑定构造器，不用反射）；构造器可见性任意，但没有无参实例构造器时生成代码无法编译。</remarks>
  public static readonly DiagnosticDescriptor ParameterlessConstructorRequired = new(
    "SBSNG0002",
    "单例类型缺少无参实例构造器",
    "类型 '{0}' 没有无参实例构造器；[Singleton] 生成的工厂方法是 'new {0}()'（编译期绑定，无反射），"
    + "请补一个任意可见性的无参实例构造器（推荐 private）",
    Category,
    DiagnosticSeverity.Error,
    true,
    "生成的工厂体直接调用目标类型的无参构造器；缺失时生成的代码必定编译失败。",
    HelpLinkBase + "#sbsng0002");

  /// <summary>SBSNG0003：目标是泛型类型。</summary>
  /// <remarks><c>Instance</c> 是静态属性，泛型类型的静态成员按封闭泛型分裂（<c>Foo&lt;int&gt;</c> 与 <c>Foo&lt;string&gt;</c> 各有独立单例），语义易错，故拒绝。</remarks>
  public static readonly DiagnosticDescriptor GenericTypeNotSupported = new(
    "SBSNG0003",
    "单例类型不能是泛型",
    "类型 '{0}' 是泛型类型；[Singleton] 生成的静态 Instance 会按封闭泛型各自分裂"
    + "（Foo<int> 与 Foo<string> 是两个不同单例），语义易错，v1 不支持",
    Category,
    DiagnosticSeverity.Error,
    true,
    "静态成员按封闭泛型分裂，无法表达单一全局实例；v1 只支持非泛型类型。",
    HelpLinkBase + "#sbsng0003");

  /// <summary>SBSNG0004：目标是嵌套类型。</summary>
  /// <remarks>生成的 partial 分部需要带完整外层类型链才能合并；避免产出命名空间层级的“幽灵类型”（编译零错误，用户类型拿不到成员）。</remarks>
  public static readonly DiagnosticDescriptor NestedTypeNotSupported = new(
    "SBSNG0004",
    "单例类型不能是嵌套类型",
    "类型 '{0}' 是嵌套类型；[Singleton] v1 不支持嵌套类型（生成产物需要带外层类型链），请把单例类型移到命名空间层级",
    Category,
    DiagnosticSeverity.Error,
    true,
    "嵌套类型的生成分部必须完整复现外层类型链，v1 尚未实现；否则会生成一个无关的命名空间级幽灵类型。",
    HelpLinkBase + "#sbsng0004");

  /// <summary>SBSNG0006：目标是 file 局部类型。</summary>
  /// <remarks>生成的 partial 分部落到命名空间层级，无法与 file-local 类型合并：编译零错误，但用户类型拿不到任何单例成员。</remarks>
  public static readonly DiagnosticDescriptor FileLocalTypeNotSupported = new(
    "SBSNG0006",
    "单例类型不能是 file 局部类型",
    "类型 '{0}' 是 file 局部类型；[Singleton] 生成的分部声明在命名空间层级，无法与 file-local 类型合并"
    + "（编译零错误，但该类型拿不到 Instance 等成员），请去掉 file 修饰符",
    Category,
    DiagnosticSeverity.Error,
    true,
    "file 局部类型的可见性限定在单个源文件，生成分部却落在命名空间层级，两者无法合并为同一类型。",
    HelpLinkBase + "#sbsng0006");

  /// <summary>SBSNG0005：目标不是普通 class（struct、interface、static、abstract、record）。</summary>
  /// <remarks>谓词放宽到 <c>TypeDeclarationSyntax</c>，误标在 struct 或 interface 上也会命中并得到明确诊断，而不是静默不生成。</remarks>
  public static readonly DiagnosticDescriptor TargetMustBePlainClass = new(
    "SBSNG0005",
    "单例类型必须是普通 class",
    "类型 '{0}' 不能作为 [Singleton] 目标：{1}；只支持非 static、非 abstract 的普通 class"
    + "（不能是 struct / interface / record）",
    Category,
    DiagnosticSeverity.Error,
    true,
    "单例成员是实例属性（Locker/AsyncLocker）与静态属性（Instance），只有普通 class 能同时承载两者。",
    HelpLinkBase + "#sbsng0005");

  /// <summary>SBSNG0007：类型自身或基类已有 <c>Instance</c>、<c>Locker</c>、<c>AsyncLocker</c> 成员。</summary>
  /// <remarks>生成成员与手写成员同名会产生 CS0102 或 CS0108，或静默隐藏；提前报错并列出冲突成员名，由用户删除手写实现。</remarks>
  public static readonly DiagnosticDescriptor ConflictingMemberPresent = new(
    "SBSNG0007",
    "单例类型已有与生成成员同名的成员",
    "类型 '{0}' 或其基类已定义以下成员，与 [Singleton] 生成的成员冲突：{1}；请删除手写的 Instance/Locker/AsyncLocker",
    Category,
    DiagnosticSeverity.Error,
    true,
    "生成器无条件生成这三个成员；同名手写成员会导致重复定义或被隐藏。",
    HelpLinkBase + "#sbsng0007");
}

