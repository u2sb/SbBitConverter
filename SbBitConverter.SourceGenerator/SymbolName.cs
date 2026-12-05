using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace SbBitConverter.SourceGenerator;

/// <summary>源码文本中的名称渲染：所有进入生成文本的类型名与成员名都必须经过该类型，以统一处理 C# 关键字转义（<c>@</c> 前缀）。</summary>
/// <remarks>直接使用 <c>symbol.Name</c> 或 <c>ToDisplayString()</c> 时，关键字标识符会产出 <c>this.class = ...</c> 这类语法错误。</remarks>
internal static class SymbolName
{
  /// <summary>类型显示格式：沿用 <see cref="SymbolDisplayFormat.CSharpErrorMessageFormat" /> 的限定名策略，并显式开启 <see cref="SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers" />。</summary>
  private static readonly SymbolDisplayFormat TypeDisplayFormat =
    SymbolDisplayFormat.CSharpErrorMessageFormat.WithMiscellaneousOptions(
      SymbolDisplayMiscellaneousOptions.UseSpecialTypes
      | SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers);

  /// <summary>把可能为 C# 关键字的标识符转义为 <c>@name</c>。</summary>
  public static string Identifier(string name)
    => SyntaxFacts.GetKeywordKind(name) == SyntaxKind.None ? name : "@" + name;

  /// <summary>类型在生成文本中的显示名（关键字安全）。</summary>
  public static string Type(ITypeSymbol typeSymbol) => typeSymbol.ToDisplayString(TypeDisplayFormat);

  /// <summary>命名空间显示名；逐段转义关键字，全局命名空间返回空串。</summary>
  public static string Namespace(INamespaceSymbol? namespaceSymbol)
  {
    if (namespaceSymbol is null || namespaceSymbol.IsGlobalNamespace)
    {
      return string.Empty;
    }

    var segments = new List<string>(4);
    for (var current = namespaceSymbol; current is { IsGlobalNamespace: false }; current = current.ContainingNamespace)
    {
      segments.Add(Identifier(current.Name));
    }

    segments.Reverse();
    return string.Join(".", segments);
  }
}
