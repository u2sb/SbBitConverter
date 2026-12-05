using System;
using System.Linq;
using System.Collections.Immutable;
using System.Globalization;
using Microsoft.CodeAnalysis;
using static SbBitConverter.SourceGenerator.ConstTable;

namespace SbBitConverter.SourceGenerator.Modeling;

/// <summary>用户自带的 <c>[StructLayout]</c> 的布局种类。</summary>
internal enum LayoutKindKind : byte
{
  /// <summary>未声明 <c>[StructLayout]</c>。</summary>
  None = 0,
  Sequential = 1,
  Explicit = 2,
  Auto = 3,
  Unknown = 4
}

/// <summary>目标类型的“形状”：只回答能否生成，不含尺寸推断。</summary>
/// <remarks>名称字段已做关键字转义；全部成员为字符串、布尔、枚举或可比较值类型，可安全参与增量缓存键。</remarks>
internal sealed record ContainerShape(
  string StructName,
  string NamespaceName,
  bool IsGlobalNamespace,
  bool IsReadonlyStruct,
  bool IsRecordStruct,
  bool HasStructLayoutAttribute,
  LayoutKindKind DeclaredLayoutKind,
  int? DeclaredSize,
  bool HasIntIndexer,
  EquatableArray<string> DeclaredMemberNames,
  LocationInfo? TypeLocation)
{
  /// <summary>单趟读取符号形状。</summary>
  public static ContainerShape Inspect(INamedTypeSymbol symbol)
  {
    var layout = symbol.GetAttributeByShortName(StructLayoutAttributeShortName, StructLayoutAttributeName);
    var memberNames = CollectMemberNames(symbol, out var hasIntIndexer);

    return new ContainerShape(
      SymbolName.Identifier(symbol.Name),
      SymbolName.Namespace(symbol.ContainingNamespace),
      symbol.ContainingNamespace.IsGlobalNamespace,
      symbol.IsReadOnly,
      symbol.IsRecord,
      layout is not null,
      ReadLayoutKind(layout),
      layout?.GetAttributeNamedArguments<int?>("Size"),
      hasIntIndexer,
      new EquatableArray<string>(memberNames),
      LocationInfo.From(symbol.Locations.FirstOrDefault()));
  }

  private static LayoutKindKind ReadLayoutKind(AttributeData? layout)
  {
    if (layout is null)
    {
      return LayoutKindKind.None;
    }

    if (layout.ConstructorArguments.Length == 0)
    {
      return LayoutKindKind.Unknown;
    }

    // [StructLayout(LayoutKind.X)] 的实参在 AttributeData 里通常是底层 int（也可能是枚举装箱），
    // 两种形态都用 IConvertible 归一，避免版本/绑定差异导致误判为“非 Explicit”。
    if (layout.ConstructorArguments[0].Value is not IConvertible convertible)
    {
      return LayoutKindKind.Unknown;
    }

    // LayoutKind: Sequential = 0, Explicit = 2, Auto = 3（1 未使用）
    return convertible.ToInt32(CultureInfo.InvariantCulture) switch
    {
      0 => LayoutKindKind.Sequential,
      2 => LayoutKindKind.Explicit,
      3 => LayoutKindKind.Auto,
      _ => LayoutKindKind.Unknown
    };
  }

  /// <summary>
  ///   单趟收集用户成员名。隐式成员与构造函数排除：生成器不会与它们撞名。
  ///   索引器只在“单 int 参数”时记为 <c>this[]</c>，避免与自定义多参数索引器误判冲突。
  /// </summary>
  private static ImmutableArray<string> CollectMemberNames(INamedTypeSymbol symbol, out bool hasIntIndexer)
  {
    hasIntIndexer = false;
    var builder = ImmutableArray.CreateBuilder<string>();
    foreach (var member in symbol.GetMembers())
    {
      if (member.IsImplicitlyDeclared)
      {
        continue;
      }

      if (member is IMethodSymbol { MethodKind: MethodKind.Constructor or MethodKind.StaticConstructor })
      {
        continue;
      }

      if (member is IPropertySymbol { IsIndexer: true } indexer)
      {
        if (indexer.Parameters.Length == 1
            && indexer.Parameters[0].Type.SpecialType == SpecialType.System_Int32)
        {
          hasIntIndexer = true;
          builder.Add("this[]");
        }

        continue;
      }

      builder.Add(member.Name);
    }

    return builder.ToImmutable();
  }
}
