using System.Text;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SbBitConverter.SourceGenerator;

/// <summary>符号与特性读取辅助。</summary>
/// <remarks>这些方法在每个结构体、每个字段上被调用，因此一律避免分配或调用 Roslyn 昂贵 API（尤其 <c>ToDisplayString()</c>）。</remarks>
internal static class SymbolExtensions
{
  /// <summary>读取命名参数的值，缺省时返回 <see langword="default" />。</summary>
  /// <typeparam name="T">参数类型。</typeparam>
  /// <param name="attributeData">目标特性。</param>
  /// <param name="name">命名参数名。</param>
  public static T? GetAttributeNamedArguments<T>(this AttributeData attributeData, string name)
  {
    foreach (var argument in attributeData.NamedArguments)
    {
      if (argument.Key == name)
      {
        return (T?)argument.Value.Value;
      }
    }

    return default;
  }

  /// <summary>按「短名预筛、全名精确比对」取特性。</summary>
  /// <remarks>短名比对走 <c>AttributeClass.Name</c> 的零分配属性访问，只有短名命中时才做完整名比较，避免对每个特性调用 <c>AttributeClass.ToDisplayString()</c>（分配 visitor、StringBuilder 与结果串）。</remarks>
  public static AttributeData? GetAttributeByShortName(this ISymbol symbol, string shortName, string fullName)
  {
    foreach (var attribute in symbol.GetAttributes())
    {
      var attributeClass = attribute.AttributeClass;
      if (attributeClass is null || attributeClass.Name != shortName)
      {
        continue;
      }

      if (attributeClass.ToDisplayString() == fullName)
      {
        return attribute;
      }
    }

    return null;
  }

  /// <summary>按短名预筛判断是否含指定特性，见 <see cref="GetAttributeByShortName" />。</summary>
  /// <param name="symbol">待查符号。</param>
  /// <param name="shortName">特性短名。</param>
  /// <param name="fullName">特性全名。</param>
  public static bool ContainsAttributeByShortName(this ISymbol symbol, string shortName, string fullName)
    => symbol.GetAttributeByShortName(shortName, fullName) is not null;

  /// <summary>安全读取第 <paramref name="index" /> 个 <see cref="int" /> 构造参数，越界或类型不符时返回 0。</summary>
  /// <param name="attribute">目标特性。</param>
  /// <param name="index">参数序号。</param>
  public static int GetIntConstructorArgument(this AttributeData attribute, int index)
    => attribute.ConstructorArguments.Length > index && attribute.ConstructorArguments[index].Value is int value
      ? value
      : 0;

  /// <summary>安全读取第 <paramref name="index" /> 个 <c>Type</c> 构造参数，越界或类型不符时返回 <see langword="null" />。</summary>
  /// <param name="attribute">目标特性。</param>
  /// <param name="index">参数序号。</param>
  public static INamedTypeSymbol? GetTypeConstructorArgument(this AttributeData attribute, int index)
    => attribute.ConstructorArguments.Length > index
      ? attribute.ConstructorArguments[index].Value as INamedTypeSymbol
      : null;

  /// <summary>读取第 <paramref name="index" /> 个 <c>Type</c> 构造参数，返回 <see cref="ITypeSymbol" />。</summary>
  /// <remarks><see cref="GetTypeConstructorArgument" /> 只认命名类型，对 <c>typeof(int[])</c> 与指针类型返回 <c>null</c>；定长容器的元素校验（SBBIT0008）需要拿到这些形态才能报错。</remarks>
  public static ITypeSymbol? GetElementTypeConstructorArgument(this AttributeData attribute, int index)
    => attribute.ConstructorArguments.Length > index
      ? attribute.ConstructorArguments[index].Value as ITypeSymbol
      : null;

  /// <summary>读取 <see cref="int" /> 命名参数，缺省时返回 <paramref name="fallback" />。</summary>
  /// <param name="attribute">目标特性。</param>
  /// <param name="name">命名参数名。</param>
  /// <param name="fallback">缺省值。</param>
  public static int GetIntNamedArgument(this AttributeData attribute, string name, int fallback = 0)
    => attribute.GetAttributeNamedArguments<int?>(name) ?? fallback;

  /// <summary>返回该类型不能作为生成目标的原因；形状受支持时返回 <see langword="null" />。</summary>
  /// <remarks>生成的 partial 分部只带简单名：泛型或嵌套类型会生成命名空间层级的同名类型（零编译错误的幽灵类型），<c>ref struct</c> 不能作泛型参数（CS0306），非 <c>partial</c> 时无法合并（CS0260）。</remarks>
  public static string? UnsupportedContainerShapeReason(this INamedTypeSymbol symbol)
  {
    if (symbol.TypeParameters.Length > 0)
    {
      return "它是泛型类型（生成的分部不带类型参数）";
    }

    if (symbol.ContainingType is not null)
    {
      return "它是嵌套类型（生成产物落在命名空间层级）";
    }

    if (symbol.IsRefLikeType)
    {
      return "它是 ref struct（不能作为泛型参数）";
    }

    if (IsFileLocalType(symbol))
    {
      return "它是 file 局部类型（生成的部分声明无法与 file-local 类型合并）";
    }

    foreach (var reference in symbol.DeclaringSyntaxReferences)
    {
      if (reference.GetSyntax() is TypeDeclarationSyntax declaration
          && !declaration.Modifiers.Any(SyntaxKind.PartialKeyword))
      {
        return "它未声明为 partial";
      }
    }

    return null;
  }
  /// <summary>用语法树判断 file 局部类型：<see cref="INamedTypeSymbol.IsFileLocal" /> 属性需要较新的 Roslyn，兼容层编译不可用。</summary>
  internal static bool IsFileLocalType(INamedTypeSymbol symbol) =>
    symbol.DeclaringSyntaxReferences.Any(static r =>
      r.GetSyntax() is TypeDeclarationSyntax declaration
      && declaration.Modifiers.Any(static m => m.Text == "file"));
}