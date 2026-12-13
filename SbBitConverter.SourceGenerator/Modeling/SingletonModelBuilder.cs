using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using SbBitConverter.SourceGenerator.Emitting;

namespace SbBitConverter.SourceGenerator.Modeling;

/// <summary>把 <c>[Singleton]</c> 标注的类型符号转换为 <see cref="SingletonModel" />，不满足生成条件时返回对应诊断。</summary>
/// <remarks>
/// 校验顺序固定为：形状（005、003、004、001）、构造器（002）、成员冲突（007）；诊断全部为 Error 且不生成，每个非法类型只报告首条命中的诊断。
/// </remarks>
internal static class SingletonModelBuilder
{
  private const string HintSuffix = "_Singleton.g.cs";

  private const string LazyArgumentName = "Lazy";

  private const string GenerateLocksArgumentName = "GenerateLocks";

  /// <summary>生成成员名（<c>Instance</c> / <c>Locker</c> / <c>AsyncLocker</c>）。</summary>
  private static readonly string[] GeneratedMemberNames = new[] { "Instance", "Locker", "AsyncLocker" };

  /// <summary>构造模型与诊断。</summary>
  /// <param name="symbol">被标注的类型符号。</param>
  /// <param name="attribute"><c>[Singleton]</c> 特性数据；为 <see langword="null" /> 时不生成也不诊断。</param>
  public static BuildResult<SingletonModel> TryBuild(INamedTypeSymbol symbol, AttributeData? attribute)
  {
    if (attribute is null)
    {
      return BuildResult<SingletonModel>.From(null);
    }

    // 形状校验必须在最前：struct/interface/record 等后续检查都不适用。
    if (GetUnsupportedClassReason(symbol) is { } classReason)
    {
      return Fail(SingletonDiagnosticDescriptors.TargetMustBePlainClass, symbol, symbol.Name, classReason);
    }

    // 泛型
    if (symbol.TypeParameters.Length > 0)
    {
      return Fail(SingletonDiagnosticDescriptors.GenericTypeNotSupported, symbol, symbol.Name);
    }

    // 嵌套
    if (symbol.ContainingType is not null)
    {
      return Fail(SingletonDiagnosticDescriptors.NestedTypeNotSupported, symbol, symbol.Name);
    }

    // file 局部类型：生成分部落到命名空间层级，与 file 类型无法合并，形成编译零错误的幽灵类型
    if (SymbolExtensions.IsFileLocalType(symbol))
    {
      return Fail(SingletonDiagnosticDescriptors.FileLocalTypeNotSupported, symbol, symbol.Name);
    }

    // partial
    if (FindNonPartialDeclaration(symbol) is { } nonPartial)
    {
      return Fail(
        SingletonDiagnosticDescriptors.TypeMustBePartial,
        new[] { symbol.Name },
        nonPartial.Identifier.GetLocation());
    }

    // 无参实例构造器
    if (!HasParameterlessInstanceConstructor(symbol))
    {
      return Fail(SingletonDiagnosticDescriptors.ParameterlessConstructorRequired, symbol, symbol.Name);
    }

    // 自身或基类已有生成成员名
    if (FindConflictingMemberNames(symbol) is { Count: > 0 } conflicts)
    {
      return Fail(
        SingletonDiagnosticDescriptors.ConflictingMemberPresent,
        symbol,
        symbol.Name,
        string.Join(", ", conflicts));
    }

    // 建模
    var containingNamespace = symbol.ContainingNamespace;
    var isGlobalNamespace = containingNamespace.IsGlobalNamespace;
    var namespaceName = isGlobalNamespace ? string.Empty : containingNamespace.ToDisplayString();

    // 手动拼完全限定名：类型名按关键字转义（如 @class），不依赖 SymbolDisplayFormat 的转义策略。
    // 目标已被拒绝嵌套，因此「命名空间 + 简单名」就是完整路径。
    var escapedTypeName = EscapeIdentifier(symbol.Name);
    var qualifiedTypeName = isGlobalNamespace
      ? "global::" + escapedTypeName
      : "global::" + namespaceName + "." + escapedTypeName;

    var model = new SingletonModel(
      HintNameBuilder.Build(namespaceName, symbol.Name, HintSuffix),
      escapedTypeName,
      qualifiedTypeName,
      namespaceName,
      isGlobalNamespace,
      // 按名字读取命名参数：默认值与 SingletonAttribute 的属性初始化保持一致
      attribute.GetAttributeNamedArguments<bool?>(LazyArgumentName) ?? true,
      attribute.GetAttributeNamedArguments<bool?>(GenerateLocksArgumentName) ?? true,
      symbol.IsSealed);

    return BuildResult<SingletonModel>.From(model);
  }

  /// <summary>构造「不生成 + 单条诊断」的结果；诊断位置取类型声明位置。</summary>
  private static BuildResult<SingletonModel> Fail(
    DiagnosticDescriptor descriptor,
    INamedTypeSymbol symbol,
    params string[] messageArgs)
    => Fail(descriptor, messageArgs, symbol.Locations.FirstOrDefault());

  /// <summary>构造「不生成 + 单条诊断」的结果。</summary>
  private static BuildResult<SingletonModel> Fail(
    DiagnosticDescriptor descriptor,
    params string[] messageArgs)
    => Fail(descriptor, messageArgs, null);

  private static BuildResult<SingletonModel> Fail(
    DiagnosticDescriptor descriptor,
    string[] messageArgs,
    Location? location)
    => BuildResult<SingletonModel>.From(null, DiagnosticInfo.Create(descriptor, location, messageArgs));

  /// <summary>返回该类型不能作为单例目标的原因；是普通 class 时返回 <see langword="null" />。</summary>
  private static string? GetUnsupportedClassReason(INamedTypeSymbol symbol)
  {
    if (symbol.TypeKind != TypeKind.Class)
    {
      return symbol.TypeKind == TypeKind.Struct
        ? "它是 struct（值类型无法承载单例的引用同一性）"
        : "它是 interface 或其他非 class 类型";
    }

    if (symbol.IsStatic)
    {
      return "它是 static class（静态成员无法 new）";
    }

    if (symbol.IsAbstract)
    {
      return "它是 abstract class（无法 new 抽象类型）";
    }

    if (symbol.IsRecord)
    {
      return "它是 record（record 的相等性/构造语义与单例冲突）";
    }

    return null;
  }

  /// <summary>找出第一个缺少 <c>partial</c> 修饰符的声明；全部声明都是 partial 时返回 <see langword="null" />。</summary>
  private static TypeDeclarationSyntax? FindNonPartialDeclaration(INamedTypeSymbol symbol)
  {
    foreach (var reference in symbol.DeclaringSyntaxReferences)
    {
      if (reference.GetSyntax() is TypeDeclarationSyntax declaration
          && !declaration.Modifiers.Any(SyntaxKind.PartialKeyword))
      {
        return declaration;
      }
    }

    return null;
  }

  /// <summary>是否存在无参实例构造器（可见性任意；隐式默认构造器也算）。</summary>
  private static bool HasParameterlessInstanceConstructor(INamedTypeSymbol symbol)
  {
    foreach (var constructor in symbol.InstanceConstructors)
    {
      if (!constructor.IsStatic && constructor.Parameters.Length == 0)
      {
        return true;
      }
    }

    return false;
  }

  /// <summary>收集与生成成员同名的成员（先查自身，再沿基类链）；返回空列表表示无冲突。</summary>
  private static List<string> FindConflictingMemberNames(INamedTypeSymbol symbol)
  {
    var conflicts = new List<string>(capacity: GeneratedMemberNames.Length);

    foreach (var memberName in GeneratedMemberNames)
    {
      for (INamedTypeSymbol? current = symbol; current is not null; current = current.BaseType)
      {
        if (current.GetMembers(memberName).Length > 0)
        {
          conflicts.Add(memberName);
          break;
        }
      }
    }

    return conflicts;
  }

  /// <summary>把可能作为 C# 关键字的类型名转义为合法标识符（如 <c>class</c> 转义为 <c>@class</c>）。</summary>
  private static string EscapeIdentifier(string name)
    => SyntaxFacts.GetKeywordKind(name) == SyntaxKind.None ? name : "@" + name;
}
