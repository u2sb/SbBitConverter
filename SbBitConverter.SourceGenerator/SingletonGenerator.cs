using System.Linq;
using System.Text;
using SbBitConverter.SourceGenerator.Emitting;
using SbBitConverter.SourceGenerator.Modeling;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace SbBitConverter.SourceGenerator;

/// <summary><c>[Singleton]</c> 增量源生成器：在用户 <c>partial class</c> 的另一分部内生成 <c>Instance</c> 与锁成员。</summary>
/// <remarks>只补成员，不改基类与接口列表；transform 只产出值可比较的 <see cref="BuildResult{T}" />（含诊断），诊断随模型进管线并在缓存命中时重放。</remarks>
[Generator]
public sealed class SingletonGenerator : IIncrementalGenerator
{
  /// <summary><c>[Singleton]</c> 的特性元数据全名。</summary>
  /// <remarks><c>ConstTable</c> 属于既有生成器的共享文件，此处自带一份常量；两处都必须是运行时库 <c>SingletonAttribute</c> 的真实全名。</remarks>
  private const string SingletonAttributeMetadataName = "Sb.Extensions.Singletons.SingletonAttribute";

  /// <summary>增量步骤跟踪名；增量性检查以字面量比对，改名会导致检查失败。</summary>
  private const string SingletonModelTrackingName = "SingletonModel";

  /// <inheritdoc />
  public void Initialize(IncrementalGeneratorInitializationContext context)
  {
    var results = context.SyntaxProvider
      .ForAttributeWithMetadataName(
        SingletonAttributeMetadataName,
        // 放宽到所有类型声明：struct/interface/record 也要命中，才能报 SBSNG0005 而非静默跳过
        static (node, _) => node is TypeDeclarationSyntax,
        static (ctx, _) => SingletonModelBuilder.TryBuild(
          (INamedTypeSymbol)ctx.TargetSymbol,
          ctx.Attributes.FirstOrDefault()))
      .Where(static result => result is not null)
      .Select(static (result, _) => result!)
      .WithTrackingName(SingletonModelTrackingName);

    context.RegisterSourceOutput(results, static (spc, result) =>
    {
      foreach (var diagnostic in result.Diagnostics)
      {
        spc.ReportDiagnostic(diagnostic.ToDiagnostic());
      }

      if (result.Model is not { } model)
      {
        return;
      }

      spc.AddSource(model.HintName, SourceText.From(SingletonEmitter.Emit(model), Encoding.UTF8));
    });
  }
}
