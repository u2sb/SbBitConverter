using System.Linq;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace SbBitConverter.SourceGenerator.Modeling;

/// <summary>一条可比较的诊断；位置用 <see cref="LocationInfo" /> 而非 Roslyn <see cref="Location" />，因此可安全作为增量模型的一部分。</summary>
/// <remarks><see cref="DiagnosticDescriptor" /> 是 <c>static readonly</c> 单例，引用相等即可；模型变化时诊断随之重放。</remarks>
internal sealed record DiagnosticInfo(
  DiagnosticDescriptor Descriptor,
  LocationInfo? Location,
  EquatableArray<string> MessageArgs)
{
  /// <summary>构造一条诊断。</summary>
  public static DiagnosticInfo Create(DiagnosticDescriptor descriptor, Location? location, params string[] messageArgs)
    => new(descriptor, LocationInfo.From(location), new EquatableArray<string>(messageArgs.ToImmutableArray()));

  /// <summary>还原为 Roslyn <see cref="Diagnostic" />。</summary>
  public Diagnostic ToDiagnostic()
    => Diagnostic.Create(Descriptor, Location?.ToLocation() ?? Microsoft.CodeAnalysis.Location.None,
      MessageArgs.ToArray());
}
