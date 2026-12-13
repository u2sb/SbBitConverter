using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using static SbBitConverter.SourceGenerator.ConstTable;

namespace SbBitConverter.SourceGenerator.Modeling;

/// <summary>尺寸在运行期求值的自定义 struct 的读写方式。</summary>
internal enum TypeSizedAccess : byte
{
  /// <summary>类型自带实例 <c>ReadFromBytes(ReadOnlySpan&lt;byte&gt;, mode)</c>，读取走两段式路径。</summary>
  InstanceReadFromBytes = 0,

  /// <summary>没有实例 <c>ReadFromBytes</c>，但提供 <c>(ReadOnlySpan&lt;byte&gt;, mode)</c> 构造器与实例 <c>WriteTo</c>，读取改走构造器。</summary>
  Constructor = 1,

  /// <summary>两者都不满足，回落到运行库泛型扩展（整块变换）。</summary>
  GenericExtension = 2
}

/// <summary>按符号解析 <see cref="TypeSizedAccess" />，并识别「未标注的多字段复合类型」（SBBIT0016）。</summary>
internal static class TypeSizedAccessResolver
{
  /// <summary>解析读写方式。</summary>
  /// <remarks>
  ///   标注了容器特性的类型由生成器自管：产物成员在同一次生成内对其他类型的符号不可见，
  ///   不能靠成员探测，只能按特性 + readonly 判定（非 readonly 容器必有实例 ReadFromBytes，
  ///   readonly 容器只有报错占位，读取走构造器）。未标注类型按符号探测手写成员。
  /// </remarks>
  public static TypeSizedAccess Resolve(ITypeSymbol type)
  {
    if (type is INamedTypeSymbol named)
    {
      if (named.ContainsAttributeByShortName(
            SbBitConverterStructAttributeShortName, SbBitConverterStructAttributeName)
          || named.ContainsAttributeByShortName(
            SbBitConverterArrayAttributeShortName, SbBitConverterArrayAttributeName))
      {
        return named.IsReadOnly
          ? TypeSizedAccess.Constructor
          : TypeSizedAccess.InstanceReadFromBytes;
      }
    }

    if (HasInstanceReadFromBytes(type))
    {
      return TypeSizedAccess.InstanceReadFromBytes;
    }

    return HasSerializationConstructor(type) && HasInstanceWriteTo(type)
      ? TypeSizedAccess.Constructor
      : TypeSizedAccess.GenericExtension;
  }

  /// <summary>类型是否为源码声明、未标注 <c>[SbBitConverterStruct]</c> 且叶子字段数不少于 2 的复合类型。</summary>
  /// <remarks>这类类型只能整块变换字节序，多字段语义会静默出错，需报 SBBIT0016 提示。</remarks>
  public static bool IsUnattributedComposite(ITypeSymbol type)
  {
    if (type is not INamedTypeSymbol named
        || named.DeclaringSyntaxReferences.Length == 0
        || named.ContainsAttributeByShortName(
          SbBitConverterStructAttributeShortName, SbBitConverterStructAttributeName))
    {
      return false;
    }

    var visited = new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
    return CountLeafFields(named, visited, 0) >= 2;
  }

  private static int CountLeafFields(INamedTypeSymbol type, HashSet<INamedTypeSymbol> visited, int depth)
  {
    if (depth > 8 || !visited.Add(type))
    {
      return 0;
    }

    var count = 0;
    foreach (var member in type.GetMembers())
    {
      if (member is not IFieldSymbol { IsImplicitlyDeclared: false, IsStatic: false, IsConst: false } field)
      {
        continue;
      }

      // 仅对自定义 struct 递归展开；基元与枚举各自计 1（int 的 TypeKind 也是 Struct，不能按此判断）。
      count += field.Type is INamedTypeSymbol nested
               && nested.SpecialType == SpecialType.None
               && nested.TypeKind == TypeKind.Struct
        ? CountLeafFields(nested, visited, depth + 1)
        : 1;
    }

    return count;
  }

  private static bool HasInstanceReadFromBytes(ITypeSymbol type)
    => FindInstanceMethod(type, "ReadFromBytes", IsReadOnlySpanByte, IsEncodingMode);

  /// <summary>实例成员是否存在且不是报错的 <c>[Obsolete]</c> 占位。</summary>
  /// <remarks>生成器给 readonly 容器发射的 ReadFromBytes 占位带 error 级 Obsolete，不能当作可用的实例读取路径。</remarks>
  private static bool IsUsableMethod(IMethodSymbol method)
  {
    foreach (var attribute in method.GetAttributes())
    {
      if (attribute.AttributeClass?.ToDisplayString() != "System.ObsoleteAttribute")
      {
        continue;
      }

      if (attribute.ConstructorArguments.Length >= 2 && attribute.ConstructorArguments[1].Value is true)
      {
        return false;
      }
    }

    return true;
  }

  private static bool HasSerializationConstructor(ITypeSymbol type)
    => type is INamedTypeSymbol named
       && named.InstanceConstructors.Any(static c => !c.IsStatic && MatchesSignature(c.Parameters, IsReadOnlySpanByte, IsEncodingMode));

  private static bool HasInstanceWriteTo(ITypeSymbol type)
    => FindInstanceMethod(type, "WriteTo", IsSpanByte, IsEncodingMode);

  private static bool FindInstanceMethod(
    ITypeSymbol type,
    string name,
    Func<ITypeSymbol, bool> first,
    Func<ITypeSymbol, bool> second)
    => type.GetMembers(name).OfType<IMethodSymbol>().Any(m =>
      m is { MethodKind: MethodKind.Ordinary, IsStatic: false, Arity: 0 }
      && IsUsableMethod(m)
      && MatchesSignature(m.Parameters, first, second));

  private static bool MatchesSignature(IReadOnlyList<IParameterSymbol> parameters, Func<ITypeSymbol, bool> first, Func<ITypeSymbol, bool> second)
    => parameters.Count == 2 && first(parameters[0].Type) && second(parameters[1].Type);

  private static bool IsReadOnlySpanByte(ITypeSymbol type) => IsSpanOf(type, "ReadOnlySpan", SpecialType.System_Byte);

  private static bool IsSpanByte(ITypeSymbol type) => IsSpanOf(type, "Span", SpecialType.System_Byte);

  private static bool IsSpanOf(ITypeSymbol type, string name, SpecialType elementType)
  {
    if (type is not INamedTypeSymbol { IsGenericType: true } named || named.TypeArguments.Length != 1)
    {
      return false;
    }

    var definition = named.OriginalDefinition;
    return definition.Name == name
           && definition.ContainingNamespace is { IsGlobalNamespace: false } ns
           && string.Equals(ns.ToDisplayString(), "System", StringComparison.Ordinal)
           && named.TypeArguments[0].SpecialType == elementType;
  }

  private static bool IsEncodingMode(ITypeSymbol type)
    => type is INamedTypeSymbol named
       && string.Equals(named.ToDisplayString(), BigAndSmallEndianEncodingModeEnum, StringComparison.Ordinal);
}
