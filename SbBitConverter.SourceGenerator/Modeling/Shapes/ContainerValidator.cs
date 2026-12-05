using System;
using System.Threading;
using System.Linq;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace SbBitConverter.SourceGenerator.Modeling;

/// <summary>规则作用的管线位掩码。共享规则写 <see cref="Array" /> | <see cref="Struct" />。</summary>
[Flags]
internal enum PipelineKind
{
  Array = 1,
  Struct = 2
}

/// <summary>校验环节；枚举声明顺序即执行顺序：先判能否生成，再判尺寸。</summary>
internal enum ValidationStage : byte
{
  Input = 0,
  Shape = 1,
  Size = 2
}

/// <summary>一条规则的执行结果。</summary>
/// <param name="Failed">是否为阻断性错误。</param>
/// <param name="SuppressGeneration">是否停止生成该类型（错误、或者“合法但无产物”）。</param>
/// <param name="Diagnostics">本规则产生的诊断（0..N 条）。</param>
internal readonly record struct RuleOutcome(
  bool Failed,
  bool SuppressGeneration,
  EquatableArray<DiagnosticInfo> Diagnostics)
{
  public static readonly RuleOutcome Pass = new(false, false, EquatableArray<DiagnosticInfo>.Empty);

  public static RuleOutcome Info(params DiagnosticInfo[] diagnostics)
    => new(false, false, new EquatableArray<DiagnosticInfo>(diagnostics.ToImmutableArray()));

  public static RuleOutcome Suppress(params DiagnosticInfo[] diagnostics)
    => new(false, true, new EquatableArray<DiagnosticInfo>(diagnostics.ToImmutableArray()));

  public static RuleOutcome Error(params DiagnosticInfo[] diagnostics)
    => new(true, true, new EquatableArray<DiagnosticInfo>(diagnostics.ToImmutableArray()));
}

/// <summary>一条校验规则：管线位掩码、校验环节与诊断 ID 加检查函数。</summary>
/// <remarks>规则表让两条管线共用同一份规则，避免两个 builder 各写一条 <c>if</c> 链导致覆盖不一致；规则集合可被反射检查。</remarks>
internal sealed class ValidationRule
{
  public ValidationRule(
    PipelineKind pipelines,
    ValidationStage stage,
    string diagnosticId,
    Func<ValidationContext, RuleOutcome> check,
    string? singlePipelineReason = null)
  {
    Pipelines = pipelines;
    Stage = stage;
    DiagnosticId = diagnosticId;
    Check = check;
    SinglePipelineReason = singlePipelineReason;
  }

  /// <summary>作用的管线。</summary>
  public PipelineKind Pipelines { get; }

  /// <summary>该规则所属的校验环节。</summary>
  public ValidationStage Stage { get; }

  /// <summary>主诊断 ID（供结构守卫测试核对）。</summary>
  public string DiagnosticId { get; }

  /// <summary>检查函数。</summary>
  public Func<ValidationContext, RuleOutcome> Check { get; }

  /// <summary>只作用于单条管线时的理由；共享规则为 <see langword="null" />。</summary>
  public string? SinglePipelineReason { get; }
}

/// <summary>校验上下文：形状 + 契约 + 一次解析好的值（避免每条规则重复 <c>ToDisplayString</c>）。</summary>
internal sealed class ValidationContext
{
  public ValidationContext(
    INamedTypeSymbol symbol,
    PipelineKind pipeline,
    ContainerShape shape,
    LayoutContract contract,
    ITypeSymbol? elementType,
    string elementTypeName,
    int declaredElementSize,
    int length,
    int mode,
    bool generateExtendedApi,
    CancellationToken cancellationToken)
  {
    Symbol = symbol;
    Pipeline = pipeline;
    Shape = shape;
    Contract = contract;
    ElementType = elementType;
    ElementTypeName = elementTypeName;
    DeclaredElementSize = declaredElementSize;
    Length = length;
    Mode = mode;
    GenerateExtendedApi = generateExtendedApi;
    CancellationToken = cancellationToken;
  }

  public INamedTypeSymbol Symbol { get; }

  public PipelineKind Pipeline { get; }

  public ContainerShape Shape { get; }

  public LayoutContract Contract { get; }

  public ITypeSymbol? ElementType { get; }

  /// <summary>元素类型显示名（数组管线）；结构体管线为空串。</summary>
  public string ElementTypeName { get; }

  /// <summary>命名参数 <c>ElementSize</c> 的原始声明值；0 表示未指定。</summary>
  public int DeclaredElementSize { get; }

  public int Length { get; }

  public int Mode { get; }

  public bool GenerateExtendedApi { get; }

  public CancellationToken CancellationToken { get; }

  public Location? Location => Shape.TypeLocation?.ToLocation();

  /// <summary>数组契约；结构体管线为 <see langword="null" />。</summary>
  public ArrayLayoutContract? Array => Contract as ArrayLayoutContract;

  /// <summary>结构体契约；数组管线为 <see langword="null" />。</summary>
  public StructLayoutContract? Struct => Contract as StructLayoutContract;

  /// <summary>解析后的元素尺寸；不可解析时为 -1。</summary>
  public int ResolvedElementSize => Array?.ResolveElementSize(DeclaredElementSize) ?? -1;

  /// <summary>总尺寸（<c>long</c>，用于溢出与 Size 等式判定）；不可解析时为 -1。</summary>
  public long TotalSize => ResolvedElementSize > 0 ? (long)ResolvedElementSize * Length : -1;

  /// <summary>契约里是否出现指针宽度类型（<c>nint</c>/<c>UIntPtr</c>）。</summary>
  public bool UsesPointerWidth
  {
    get
    {
      if (Array?.InferredElementSize.Channel == SizeChannel.PlatformPointer)
      {
        return true;
      }

      var contract = Struct;
      return contract is not null && FieldsContainPointerWidth(contract.Fields);
    }
  }

  private static bool FieldsContainPointerWidth(EquatableArray<FieldModel> fields)
  {
    for (var i = 0; i < fields.Count; i++)
    {
      if (fields[i].Size.Channel == SizeChannel.PlatformPointer)
      {
        return true;
      }
    }

    return false;
  }
}

/// <summary>校验结果：上下文（供 builder 组 model）+ 诊断 + 是否停止生成。</summary>
internal sealed class ValidationResult
{
  public ValidationResult(ValidationContext context, EquatableArray<DiagnosticInfo> diagnostics, bool suppressed)
  {
    Context = context;
    Diagnostics = diagnostics;
    Suppressed = suppressed;
  }

  public ValidationContext Context { get; }

  public EquatableArray<DiagnosticInfo> Diagnostics { get; }

  public bool Suppressed { get; }
}

/// <summary>
///   规则引擎：两条管线共用的唯一校验入口。按 <see cref="ValidationRules.All" /> 的声明顺序
///   依次执行，遇到阻断性结果即 fail-fast，其余诊断照常累积。
/// </summary>
internal static class ContainerValidator
{
  public static ValidationResult Validate(ValidationContext context)
  {
    var diagnostics = ImmutableArray.CreateBuilder<DiagnosticInfo>();
    foreach (var rule in ValidationRules.All)
    {
      if ((rule.Pipelines & context.Pipeline) == 0)
      {
        continue;
      }

      context.CancellationToken.ThrowIfCancellationRequested();
      var outcome = rule.Check(context);
      foreach (var diagnostic in outcome.Diagnostics)
      {
        diagnostics.Add(diagnostic);
      }

      if (outcome.Failed || outcome.SuppressGeneration)
      {
        return new ValidationResult(context, new EquatableArray<DiagnosticInfo>(diagnostics.ToImmutable()), true);
      }
    }

    return new ValidationResult(context, new EquatableArray<DiagnosticInfo>(diagnostics.ToImmutable()), false);
  }
}
