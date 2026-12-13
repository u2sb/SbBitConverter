using System;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using static SbBitConverter.SourceGenerator.ConstTable;

namespace SbBitConverter.SourceGenerator.Modeling;

/// <summary>共享规则表：按 <see cref="ValidationStage" /> 排序，并用管线位掩码声明作用域。</summary>
/// <remarks>每条规则只读 <see cref="ValidationContext" />，不做 I/O、不抛异常；诊断文案集中在 <see cref="DiagnosticDescriptors" />。</remarks>
internal static class ValidationRules
{
  private static readonly string[] ArrayGeneratedMemberNames =
  {
    "ToByteArray", "WriteTo", "Length", "Count", "AsSpan", "Slice", "_item0"
  };

  private static readonly string[] StructGeneratedMemberNames =
  {
    "ToByteArray", "WriteTo"
  };

  private static readonly string[] ExtendedMemberNames =
  {
    "TryRead", "TryWriteTo", "ToPooledBytes", "View", "ReadOnlyView"
  };

  /// <summary>全部规则，按 Input、Shape、Size 的声明顺序执行。</summary>
  public static readonly System.Collections.Immutable.ImmutableArray<ValidationRule> All =
    System.Collections.Immutable.ImmutableArray.Create(
      // 输入
      new ValidationRule(PipelineKind.Array | PipelineKind.Struct, ValidationStage.Input,
        "SBBIT0004", CheckAttributeArguments),

      // 形状：能否生成
      new ValidationRule(PipelineKind.Array, ValidationStage.Shape, "SBBIT0011", CheckBothAttributes,
        "同一类型同时标注两个特性时只在数组侧报 011；结构体侧会因无 [FieldOffset] 报 003，重复报 011 没有信息增量"),
      new ValidationRule(PipelineKind.Array | PipelineKind.Struct, ValidationStage.Shape,
        "SBBIT0010", CheckTargetShape),
      new ValidationRule(PipelineKind.Array, ValidationStage.Shape, "SBBIT0012", CheckDeclaredLayoutKind,
        "结构体管线从不补发 [StructLayout]（B-12 只补文档契约），因此“非 Explicit”只对数组侧是生成缺陷"),
      new ValidationRule(PipelineKind.Array | PipelineKind.Struct, ValidationStage.Shape,
        "SBBIT0014", CheckMemberConflicts),
      new ValidationRule(PipelineKind.Struct, ValidationStage.Shape, "SBBIT0003", CheckStructHasFields,
        "结构体管线专有：没有 [FieldOffset] 字段就无产物可生成"),

      // 尺寸
      new ValidationRule(PipelineKind.Array, ValidationStage.Size, "SBBIT0008", CheckElementUnmanaged,
        "元素是否可参与定长布局只有数组管线有“元素类型”概念；结构体字段的同名问题由 002 表达"),
      new ValidationRule(PipelineKind.Array, ValidationStage.Size, "SBBIT0006", CheckElementSizeRequired,
        "ElementSize 是 [SbBitConverterArray] 的命名参数，结构体管线无对应契约"),
      new ValidationRule(PipelineKind.Array, ValidationStage.Size, "SBBIT0007", CheckElementSizeMismatch,
        "显式 ElementSize 与推断值比较只存在于数组管线"),
      new ValidationRule(PipelineKind.Array, ValidationStage.Size, "SBBIT0009", CheckTotalSizeOverflow,
        "Length × ElementSize 只存在于数组管线"),
      new ValidationRule(PipelineKind.Array, ValidationStage.Size, "SBBIT0012", CheckDeclaredSize,
        "Size 等式只对数组容器是必需的；结构体侧由 Unsafe.SizeOf 使用而不校验 Size（见 B-12）"),
      new ValidationRule(PipelineKind.Array, ValidationStage.Size, "SBBIT0001", CheckElementTypeTrap,
        "元素侧 char/bool 提示；结构体字段侧由同 ID 的 CheckStructFieldTrap 报告"),
      new ValidationRule(PipelineKind.Array, ValidationStage.Size, "SBBIT0005", CheckDecimalMode,
        "编码模式来自 [SbBitConverterArray] 的构造参数，结构体管线表达不了“逐元素模式”"),
      new ValidationRule(PipelineKind.Struct, ValidationStage.Size, "SBBIT0002", CheckStructFieldSupport,
        "002 描述的是“字段被跳过”，只有结构体管线逐字段发射时才成立"),
      new ValidationRule(PipelineKind.Struct, ValidationStage.Size, "SBBIT0001", CheckStructFieldTrap,
        "字段侧 char/bool 提示；数组元素侧由同 ID 的 CheckElementTypeTrap 报告"),
      new ValidationRule(PipelineKind.Array | PipelineKind.Struct, ValidationStage.Size, "SBBIT0016", CheckUnattributedComposite));

  // 输入

  private static RuleOutcome CheckAttributeArguments(ValidationContext context)
  {
    if (context.Pipeline == PipelineKind.Array)
    {
      if (context.Length <= 0)
      {
        return RuleOutcome.Error(DiagnosticInfo.Create(
          DiagnosticDescriptors.ArrayLengthInvalid, context.Location,
          context.Symbol.Name, $"Length = {context.Length}，必须为正"));
      }

      if (context.DeclaredElementSize < 0)
      {
        return RuleOutcome.Error(DiagnosticInfo.Create(
          DiagnosticDescriptors.ArrayLengthInvalid, context.Location,
          context.Symbol.Name, $"ElementSize = {context.DeclaredElementSize}，不得为负"));
      }
    }

    if (context.Mode is < 0 or > 3)
    {
      return RuleOutcome.Error(DiagnosticInfo.Create(
        DiagnosticDescriptors.ArrayLengthInvalid, context.Location,
        context.Symbol.Name, $"编码模式 {context.Mode} 越界，必须在 0..3 之间"));
    }

    return RuleOutcome.Pass;
  }

  // 形状

  private static RuleOutcome CheckBothAttributes(ValidationContext context)
  {
    if (!context.Symbol.ContainsAttributeByShortName(
          SbBitConverterStructAttributeShortName, SbBitConverterStructAttributeName))
    {
      return RuleOutcome.Pass;
    }

    return RuleOutcome.Error(DiagnosticInfo.Create(
      DiagnosticDescriptors.BothAttributesApplied, context.Location, context.Symbol.Name));
  }

  private static RuleOutcome CheckTargetShape(ValidationContext context)
  {
    return context.Symbol.UnsupportedContainerShapeReason() is { } reason
      ? RuleOutcome.Error(DiagnosticInfo.Create(
        DiagnosticDescriptors.TargetTypeShapeInvalid, context.Location, context.Symbol.Name, reason))
      : RuleOutcome.Pass;
  }

  private static RuleOutcome CheckDeclaredLayoutKind(ValidationContext context)
  {
    if (!context.Shape.HasStructLayoutAttribute
        || context.Shape.DeclaredLayoutKind == LayoutKindKind.Explicit)
    {
      return RuleOutcome.Pass;
    }

    return RuleOutcome.Error(DiagnosticInfo.Create(
      DiagnosticDescriptors.UserStructLayoutContractInvalid,
      context.Location,
      context.Symbol.Name,
      $"自带 [StructLayout] 的 LayoutKind 不是 Explicit（实际为 {LayoutKindName(context.Shape.DeclaredLayoutKind)}）"
      + "；[FieldOffset] 只能用于 Explicit 布局，生成器无法在另一分部改写该特性",
      ExpectedSizeText(context)));
  }

  private static RuleOutcome CheckMemberConflicts(ValidationContext context)
  {
    var conflicts = new List<string>(4);

    foreach (var generatedName in EnumerateGeneratedMemberNames(context))
    {
      if (ContainsDeclaredMember(context.Shape, generatedName) && !conflicts.Contains(generatedName))
      {
        conflicts.Add(generatedName);
      }
    }

    return conflicts.Count == 0
      ? RuleOutcome.Pass
      : RuleOutcome.Error(DiagnosticInfo.Create(
        DiagnosticDescriptors.GeneratedMemberConflict,
        context.Location,
        context.Symbol.Name,
        string.Join(", ", conflicts)));
  }

  private static RuleOutcome CheckStructHasFields(ValidationContext context)
  {
    var contract = context.Struct;
    if (contract is null || contract.Fields.Count > 0)
    {
      return RuleOutcome.Pass;
    }

    return RuleOutcome.Suppress(DiagnosticInfo.Create(
      DiagnosticDescriptors.NoFieldOffsetMembers, context.Location, context.Symbol.Name));
  }

  // 尺寸（数组）

  private static RuleOutcome CheckElementUnmanaged(ValidationContext context)
  {
    var array = context.Array;
    if (array is null || array.InferredElementSize.Kind != SizeKind.Unsupported)
    {
      return RuleOutcome.Pass;
    }

    return RuleOutcome.Error(DiagnosticInfo.Create(
      DiagnosticDescriptors.ElementTypeNotUnmanaged,
      context.Location,
      context.Symbol.Name,
      context.ElementTypeName,
      array.InferredElementSize.Reason ?? "类型不是 unmanaged 值类型"));
  }

  private static RuleOutcome CheckElementSizeRequired(ValidationContext context)
  {
    var array = context.Array;
    if (array is null
        || array.InferredElementSize.Kind != SizeKind.RuntimeDetermined
        || context.DeclaredElementSize > 0)
    {
      return RuleOutcome.Pass;
    }

    var reason = array.InferredElementSize.Channel == SizeChannel.PlatformPointer
      ? "指针宽度（nint/UIntPtr）在运行期才确定，必须显式指定 ElementSize"
      : "自定义 struct 的尺寸只能由 Unsafe.SizeOf 在运行期求值";

    return RuleOutcome.Error(DiagnosticInfo.Create(
      DiagnosticDescriptors.ElementSizeUninferrable,
      context.Location,
      context.Symbol.Name,
      context.ElementTypeName,
      reason));
  }

  private static RuleOutcome CheckElementSizeMismatch(ValidationContext context)
  {
    var array = context.Array;
    if (array is null
        || array.InferredElementSize.Kind != SizeKind.Known
        || array.InferredElementSize.Bytes <= 0
        || context.DeclaredElementSize <= 0
        || context.DeclaredElementSize == array.InferredElementSize.Bytes)
    {
      return RuleOutcome.Pass;
    }

    return RuleOutcome.Error(DiagnosticInfo.Create(
      DiagnosticDescriptors.ElementSizeMismatch,
      context.Location,
      context.Symbol.Name,
      context.DeclaredElementSize.ToString(),
      context.ElementTypeName,
      array.InferredElementSize.Bytes.ToString()));
  }

  private static RuleOutcome CheckTotalSizeOverflow(ValidationContext context)
  {
    var elementSize = context.ResolvedElementSize;
    if (elementSize <= 0)
    {
      return RuleOutcome.Pass;
    }

    var totalSize = (long)context.Length * elementSize;
    return totalSize <= int.MaxValue
      ? RuleOutcome.Pass
      : RuleOutcome.Error(DiagnosticInfo.Create(
        DiagnosticDescriptors.ArrayTotalSizeOverflow,
        context.Location,
        context.Symbol.Name,
        context.Length.ToString(),
        elementSize.ToString(),
        totalSize.ToString()));
  }

  private static RuleOutcome CheckDeclaredSize(ValidationContext context)
  {
    if (!context.Shape.HasStructLayoutAttribute
        || context.Shape.DeclaredLayoutKind != LayoutKindKind.Explicit)
    {
      return RuleOutcome.Pass;
    }

    var expectedSize = context.TotalSize;
    var declaredSize = context.Shape.DeclaredSize;

    if (declaredSize is null || declaredSize <= 0)
    {
      return RuleOutcome.Error(DiagnosticInfo.Create(
        DiagnosticDescriptors.UserStructLayoutContractInvalid,
        context.Location,
        context.Symbol.Name,
        "未声明正的 Size（[StructLayout] 缺 Size 时 CLR 视作“未指定”，容器退化为单元素大小）",
        ExpectedSizeText(context)));
    }

    return expectedSize > 0 && declaredSize.Value != expectedSize
      ? RuleOutcome.Error(DiagnosticInfo.Create(
        DiagnosticDescriptors.UserStructLayoutContractInvalid,
        context.Location,
        context.Symbol.Name,
        $"声明的 Size = {declaredSize.Value}，而 ElementSize × Length = {expectedSize}",
        ExpectedSizeText(context)))
      : RuleOutcome.Pass;
  }

  private static RuleOutcome CheckElementTypeTrap(ValidationContext context)
  {
    var element = context.ElementType;
    if (element is null
        || element.SpecialType is not (SpecialType.System_Char or SpecialType.System_Boolean))
    {
      return RuleOutcome.Pass;
    }

    return RuleOutcome.Info(DiagnosticInfo.Create(
      DiagnosticDescriptors.ElementTypeSizeTrap,
      context.Location,
      context.ElementTypeName,
      Math.Max(context.ResolvedElementSize, 0).ToString(),
      SizeTrapSuggestion(element.SpecialType)));
  }

  private static RuleOutcome CheckDecimalMode(ValidationContext context)
  {
    if (context.ElementType?.SpecialType != SpecialType.System_Decimal || context.Mode == 0)
    {
      return RuleOutcome.Pass;
    }

    return RuleOutcome.Info(DiagnosticInfo.Create(
      DiagnosticDescriptors.DecimalWithNonDefaultMode,
      context.Location,
      context.Symbol.Name,
      EncodingModeName(context.Mode)));
  }

  // 尺寸（结构体）

  private static RuleOutcome CheckStructFieldSupport(ValidationContext context)
  {
    var contract = context.Struct;
    if (contract is null)
    {
      return RuleOutcome.Pass;
    }

    var diagnostics = new List<DiagnosticInfo>(4);
    foreach (var field in contract.Fields)
    {
      var reason = GetFieldSupportReason(field);
      if (reason is null)
      {
        continue;
      }

      diagnostics.Add(DiagnosticInfo.Create(
        DiagnosticDescriptors.FieldSizeUndeterminable,
        field.Location?.ToLocation(),
        field.Name,
        field.TypeName,
        reason));
    }

    return diagnostics.Count == 0 ? RuleOutcome.Pass : RuleOutcome.Info(diagnostics.ToArray());
  }

  private static RuleOutcome CheckStructFieldTrap(ValidationContext context)
  {
    var contract = context.Struct;
    if (contract is null)
    {
      return RuleOutcome.Pass;
    }

    var diagnostics = new List<DiagnosticInfo>(4);
    foreach (var field in contract.Fields)
    {
      if (!field.IsSizeTrapType)
      {
        continue;
      }

      diagnostics.Add(DiagnosticInfo.Create(
        DiagnosticDescriptors.ElementTypeSizeTrap,
        field.Location?.ToLocation(),
        field.TypeName,
        field.Size.Kind == SizeKind.Known ? field.Size.Bytes.ToString() : "?",
        "char 是 UTF-16 码元（2 字节）；bool 的 unmanaged 尺寸是 1 字节，而 Win32 BOOL 是 4 字节"));
    }

    return diagnostics.Count == 0 ? RuleOutcome.Pass : RuleOutcome.Info(diagnostics.ToArray());
  }

  /// <summary>SBBIT0016：未标注容器的多字段复合类型只能整块变换字节序，需提示标注。</summary>
  private static RuleOutcome CheckUnattributedComposite(ValidationContext context)
  {
    if (context.Pipeline == PipelineKind.Array)
    {
      var element = context.ElementType;
      if (element is null
          || TypeSizedAccessResolver.Resolve(element) != TypeSizedAccess.GenericExtension
          || !TypeSizedAccessResolver.IsUnattributedComposite(element))
      {
        return RuleOutcome.Pass;
      }

      return RuleOutcome.Info(DiagnosticInfo.Create(
        DiagnosticDescriptors.UnattributedCompositeType,
        context.Location,
        context.ElementTypeName));
    }

    var contract = context.Struct;
    if (contract is null)
    {
      return RuleOutcome.Pass;
    }

    var diagnostics = new List<DiagnosticInfo>(4);
    foreach (var field in contract.Fields)
    {
      if (field.Access == TypeSizedAccess.GenericExtension && field.IsUnattributedComposite)
      {
        diagnostics.Add(DiagnosticInfo.Create(
          DiagnosticDescriptors.UnattributedCompositeType,
          field.Location?.ToLocation(),
          field.TypeName));
      }
    }

    return diagnostics.Count == 0 ? RuleOutcome.Pass : RuleOutcome.Info(diagnostics.ToArray());
  }


  private static string? GetFieldSupportReason(FieldModel field)
  {
    if (field.Kind == FieldKind.StaticOrConst)
    {
      return "static/const 字段不参与实例布局";
    }

    if (!field.Size.IsUsable)
    {
      return field.Size.Reason ?? "类型不是 unmanaged 值类型";
    }

    if (!field.Size.IsStructFieldEmittable)
    {
      return $"尺寸 {field.Size.Bytes} 不被支持（仅支持 1/2/4/8 或自定义 struct 的 Unsafe.SizeOf）";
    }

    if (!field.CanWriteInConstructor && !field.CanWriteOnRead)
    {
      return "属性没有可写 setter，无法写入";
    }

    return null;
  }

  private static IEnumerable<string> EnumerateGeneratedMemberNames(ValidationContext context)
  {
    var names = context.Pipeline == PipelineKind.Array
      ? ArrayGeneratedMemberNames
      : StructGeneratedMemberNames;

    foreach (var name in names)
    {
      yield return name;
    }

    // ReadFromBytes 总会发射：可写容器发射真实现，readonly 容器发射报错占位（见生成产物契约）。
    yield return "ReadFromBytes";

    if (!context.GenerateExtendedApi)
    {
      yield break;
    }

    foreach (var name in ExtendedMemberNames)
    {
      yield return name;
    }
  }

  private static bool ContainsDeclaredMember(ContainerShape shape, string name)
  {
    for (var i = 0; i < shape.DeclaredMemberNames.Count; i++)
    {
      if (string.Equals(shape.DeclaredMemberNames[i], name, StringComparison.Ordinal))
      {
        return true;
      }
    }

    return false;
  }

  private static string ExpectedSizeText(ValidationContext context)
    => context.TotalSize > 0 ? context.TotalSize.ToString() : "无法确定";

  private static string LayoutKindName(LayoutKindKind kind) => kind switch
  {
    LayoutKindKind.Sequential => "Sequential",
    LayoutKindKind.Explicit => "Explicit",
    LayoutKindKind.Auto => "Auto",
    LayoutKindKind.Unknown => "未知",
    _ => "未声明"
  };

  private static string EncodingModeName(int mode) => mode switch
  {
    0 => "DCBA",
    1 => "ABCD",
    2 => "BADC",
    3 => "CDAB",
    _ => mode.ToString()
  };

  private static string SizeTrapSuggestion(SpecialType specialType)
    => specialType == SpecialType.System_Char
      ? "C# char 是 UTF-16 码元（2 字节）；若协议为 1 字节请改用 byte"
      : "C# bool 的 unmanaged 尺寸是 1 字节；若要与 Win32 BOOL（4 字节）互通请改用 int";
}
