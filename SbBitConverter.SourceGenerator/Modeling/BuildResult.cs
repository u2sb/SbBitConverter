using System.Linq;
using System.Collections.Immutable;

namespace SbBitConverter.SourceGenerator.Modeling;

/// <summary>建模结果：可能为 <see langword="null" /> 的模型加需要报告的诊断；<c>Model</c> 为 <see langword="null" /> 表示不生成代码。</summary>
/// <remarks>不直接返回 <c>T?</c>，因为存在既不产出模型又必须报告诊断的情况（如 SBBIT0003、SBBIT0004）；诊断随模型进入增量管线，缓存命中时才会被重放。</remarks>
internal sealed record BuildResult<T>(T? Model, EquatableArray<DiagnosticInfo> Diagnostics)
  where T : class
{
  /// <summary>构造结果。</summary>
  public static BuildResult<T> From(T? model, params DiagnosticInfo[] diagnostics)
    => new(model, new EquatableArray<DiagnosticInfo>(diagnostics.ToImmutableArray()));
}
