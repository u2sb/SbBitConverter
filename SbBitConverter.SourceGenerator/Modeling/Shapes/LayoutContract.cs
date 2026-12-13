using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using static SbBitConverter.SourceGenerator.ConstTable;

namespace SbBitConverter.SourceGenerator.Modeling;

/// <summary>
///   尺寸/布局契约。两条管线各有一种实现，校验规则只读本抽象，不关心来自哪条管线。
/// </summary>
internal abstract record LayoutContract;

/// <summary><c>[SbBitConverterArray]</c> 的契约：元素尺寸 × <c>Length</c>。</summary>
/// <param name="InferredElementSize">由元素类型符号推断出的尺寸三态。</param>
internal sealed record ArrayLayoutContract(SizeState InferredElementSize) : LayoutContract
{
  /// <summary>最终元素尺寸：显式声明优先；否则取可推断的已知值；都不可得返回 -1。</summary>
  public int ResolveElementSize(int declaredElementSize)
    => declaredElementSize > 0
      ? declaredElementSize
      : InferredElementSize.Kind == SizeKind.Known
        ? InferredElementSize.Bytes
        : -1;
}

/// <summary><c>[SbBitConverterStruct]</c> 的契约：按 <c>[FieldOffset]</c> 收集的字段列表，保持成员声明顺序。</summary>
/// <remarks>字段遍历只做一次，同时产出成员名、类型名、尺寸、写入目标与可写性。</remarks>
internal sealed record StructLayoutContract(EquatableArray<FieldModel> Fields) : LayoutContract
{
  /// <summary>收集字段；调用方负责形状校验。</summary>
  public static StructLayoutContract Build(INamedTypeSymbol symbol, CancellationToken cancellationToken)
  {
    var members = symbol.GetMembers();

    // 预建属性符号到隐式 backing field 的索引，避免每个属性重扫全部字段。
    Dictionary<ISymbol, IFieldSymbol>? backingFields = null;
    foreach (var member in members)
    {
      if (member is IFieldSymbol { IsImplicitlyDeclared: true, AssociatedSymbol: { } associated } backing)
      {
        backingFields ??= new Dictionary<ISymbol, IFieldSymbol>(SymbolEqualityComparer.Default);
        backingFields[associated] = backing;
      }
    }

    var builder = ImmutableArray.CreateBuilder<FieldModel>();
    foreach (var member in members)
    {
      cancellationToken.ThrowIfCancellationRequested();

      switch (member)
      {
        case IFieldSymbol { IsImplicitlyDeclared: false } field:
        {
          if (GetFieldOffset(field) is { } offset)
          {
            var kind = field.IsConst || field.IsStatic ? FieldKind.StaticOrConst : FieldKind.Field;
            var size = Utils.SizeStateOf(field.Type);
            var typeSized = size.Channel == SizeChannel.UnsafeSizeOf;
            builder.Add(new FieldModel(
              SymbolName.Identifier(field.Name),
              SymbolName.Type(field.Type),
              offset,
              size,
              null,
              kind,
              field.IsReadOnly,
              CanWriteInConstructor: kind == FieldKind.Field,
              CanWriteOnRead: kind == FieldKind.Field && !field.IsReadOnly,
              LocationInfo.From(field.Locations.FirstOrDefault()),
              field.Type.SpecialType is SpecialType.System_Char or SpecialType.System_Boolean,
              typeSized ? TypeSizedAccessResolver.Resolve(field.Type) : TypeSizedAccess.InstanceReadFromBytes,
              typeSized && TypeSizedAccessResolver.IsUnattributedComposite(field.Type)));
          }

          break;
        }

        case IPropertySymbol property:
        {
          if (backingFields is not null
              && backingFields.TryGetValue(property, out var backing)
              && GetFieldOffset(backing) is { } offset)
          {
            var setMethod = property.SetMethod;
            var isInitOnly = setMethod is { IsInitOnly: true };
            var size = Utils.SizeStateOf(property.Type);
            var typeSized = size.Channel == SizeChannel.UnsafeSizeOf;
            builder.Add(new FieldModel(
              SymbolName.Identifier(property.Name),
              SymbolName.Type(property.Type),
              offset,
              size,
              SymbolName.Identifier(property.Name),
              FieldKind.Property,
              IsReadonly: setMethod is null || isInitOnly,
              CanWriteInConstructor: setMethod is not null,
              CanWriteOnRead: setMethod is { IsInitOnly: false },
              LocationInfo.From(property.Locations.FirstOrDefault()),
              property.Type.SpecialType is SpecialType.System_Char or SpecialType.System_Boolean,
              typeSized ? TypeSizedAccessResolver.Resolve(property.Type) : TypeSizedAccess.InstanceReadFromBytes,
              typeSized && TypeSizedAccessResolver.IsUnattributedComposite(property.Type)));
          }

          break;
        }
      }
    }

    return new StructLayoutContract(new EquatableArray<FieldModel>(builder.ToImmutable()));
  }

  /// <summary>
  ///   安全读取 <c>[FieldOffset]</c> 参数：参数缺失的畸形特性不应让生成器抛异常（CS8785 会丢掉整次生成）。
  /// </summary>
  private static int? GetFieldOffset(IFieldSymbol field)
  {
    var attribute = field.GetAttributeByShortName(FieldOffsetAttributeShortName, FieldOffsetAttributeName);
    return attribute is { ConstructorArguments.Length: > 0 } data
           && data.ConstructorArguments[0].Value is int offset
      ? offset
      : null;
  }
}
