using System;
using System.Threading;
using System.Linq;
using System.Text;
using SbBitConverter.SourceGenerator.Emitting;
using SbBitConverter.SourceGenerator.Modeling;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using static SbBitConverter.SourceGenerator.ConstTable;

namespace SbBitConverter.SourceGenerator;

/// <summary>SbBitConverterArray / SbBitConverterStruct 增量源生成器：只装配 pipeline。</summary>
/// <remarks>语义分析在 <c>Modeling</c>、文本生成在 <c>Emitting</c>；transform 输出值可比较的 record，不把 Compilation 带进模型；平台投影为 <see cref="PlatformInfo" />。</remarks>
[Generator]
public sealed class SbStructGenerator : IIncrementalGenerator
{
  /// <inheritdoc />
  public void Initialize(IncrementalGeneratorInitializationContext context)
  {
    // 平台信息：投影为值 record（可比较），替代把 Compilation 带进模型
    var platform = context.CompilationProvider
      .Select(static (compilation, _) => Utils.GetPlatformInfo(compilation.Options.Platform))
      .WithTrackingName(PointerSizeTrackingName);

    var arrayResults = context.SyntaxProvider
      .ForAttributeWithMetadataName(
        SbBitConverterArrayAttributeName,
        static (node, _) => IsContainerDeclaration(node),
        static (ctx, cancellationToken) => Guarded(
          () => ArrayModelBuilder.TryBuild(
            (INamedTypeSymbol)ctx.TargetSymbol,
            ctx.Attributes.FirstOrDefault(),
            cancellationToken),
          ctx.TargetNode.GetLocation(),
          ctx.TargetSymbol.Name))
      .Where(static result => result is not null)
      .Select(static (result, _) => result!)
      .WithTrackingName(ArrayModelTrackingName);

    var structResults = context.SyntaxProvider
      .ForAttributeWithMetadataName(
        SbBitConverterStructAttributeName,
        static (node, _) => IsContainerDeclaration(node),
        static (ctx, cancellationToken) => Guarded(
          () => StructModelBuilder.TryBuild(
            (INamedTypeSymbol)ctx.TargetSymbol,
            ctx.Attributes.FirstOrDefault(),
            cancellationToken),
          ctx.TargetNode.GetLocation(),
          ctx.TargetSymbol.Name))
      .Where(static result => result is not null)
      .Select(static (result, _) => result!)
      .WithTrackingName(StructModelTrackingName);

    context.RegisterSourceOutput(arrayResults.Combine(platform), static (spc, pair) =>
    {
      foreach (var diagnostic in pair.Left.Diagnostics)
      {
        spc.ReportDiagnostic(diagnostic.ToDiagnostic());
      }

      if (pair.Left.Model is not { } model)
      {
        return;
      }

      ReportPointerWidthDiagnostic(spc, pair.Right, model.UsesPointerWidth, model.StructName, model.TypeLocation);
      spc.AddSource(model.HintName, SourceText.From(ArrayEmitter.Emit(model, pair.Right.PointerSize), Encoding.UTF8));
    });

    context.RegisterSourceOutput(structResults.Combine(platform), static (spc, pair) =>
    {
      foreach (var diagnostic in pair.Left.Diagnostics)
      {
        spc.ReportDiagnostic(diagnostic.ToDiagnostic());
      }

      if (pair.Left.Model is not { } model)
      {
        return;
      }

      ReportPointerWidthDiagnostic(spc, pair.Right, model.UsesPointerWidth, model.StructName, model.TypeLocation);
      spc.AddSource(model.HintName, SourceText.From(StructEmitter.Emit(model, pair.Right.PointerSize), Encoding.UTF8));
    });
  }

  /// <summary>容器目标声明谓词：除普通 <c>struct</c> 外，同时放行 <c>record struct</c>。</summary>
  private static bool IsContainerDeclaration(SyntaxNode node)
    => node is StructDeclarationSyntax
       || (node is RecordDeclarationSyntax record
           && record.ClassOrStructKeyword.IsKind(SyntaxKind.StructKeyword));

  /// <summary><c>AnyCpu</c> 编译下使用了指针宽度类型时报 SBBIT0015（Info）。</summary>
  /// <remarks>在输出时报告，因为是否 AnyCpu 来自 <c>Compilation</c>，不能进 transform 的缓存键。</remarks>
  private static void ReportPointerWidthDiagnostic(
    SourceProductionContext context,
    PlatformInfo platform,
    bool usesPointerWidth,
    string typeName,
    LocationInfo? typeLocation)
  {
    if (!platform.IsAnyCpu || !usesPointerWidth)
    {
      return;
    }

    context.ReportDiagnostic(DiagnosticInfo.Create(
      DiagnosticDescriptors.PointerWidthRuntimeDetermined,
      typeLocation?.ToLocation(),
      typeName).ToDiagnostic());
  }

  /// <summary>
  ///   隔离生成器自身异常：单个类型失败只报 SBBIT0013，其余类型照常生成。
  ///   <para><see cref="OperationCanceledException" /> 必须穿透，不能被兜底吞掉。</para>
  /// </summary>
  private static BuildResult<T> Guarded<T>(
    Func<BuildResult<T>> body,
    Location? location,
    string typeName)
    where T : class
  {
    try
    {
      return body();
    }
    catch (OperationCanceledException)
    {
      throw;
    }
    catch (Exception exception) when (exception is not OutOfMemoryException)
    {
      return BuildResult<T>.From(null, DiagnosticInfo.Create(
        DiagnosticDescriptors.GeneratorInternalError,
        location,
        typeName,
        exception.GetType().Name,
        exception.Message));
    }
  }
}
