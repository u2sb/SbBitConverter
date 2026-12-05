using System.Diagnostics;
using SbBitConverter.SourceGenerator.Tests.Infrastructure;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;
using Xunit.Abstractions;

namespace SbBitConverter.SourceGenerator.Tests;

/// <summary>生成器构建期性能基线：只测量并输出耗时，不做结果判定。</summary>
/// <remarks>耗时随机器波动，数值仅供参考。</remarks>
public class GeneratorPerfBaselineTests(ITestOutputHelper output)
{
  private const int Iterations = 20;

  private const string UnrelatedFile = "namespace Unrelated.Perf { internal sealed class X { } }";

  private static CSharpCompilation FirstCompilation()
    => GeneratorTestHost.CreateCompilation(GeneratorTestHost.ModelsSource, "PerfAsm1");

  private static CSharpCompilation SecondCompilation(CSharpCompilation first)
    => first.AddSyntaxTrees(CSharpSyntaxTree.ParseText(UnrelatedFile, new CSharpParseOptions(LanguageVersion.Preview)));

  /// <summary>冷启动：全新驱动 + 全新编译，必然全量执行。</summary>
  [Fact]
  public void Models_Generator_Cold_Run_Duration()
  {
    GeneratorTestHost.RunOnce(GeneratorTestHost.ModelsSource); // 预热（JIT + 首次语义分析）

    var sw = Stopwatch.StartNew();
    for (var i = 0; i < Iterations; i++)
    {
      GeneratorTestHost.RunOnce(GeneratorTestHost.ModelsSource);
    }

    sw.Stop();
    var perRun = sw.Elapsed.TotalMilliseconds / Iterations;
    output.WriteLine($"冷启动平均耗时：{perRun:F2} ms/次（N={Iterations}）");
    output.WriteLine("注：冷启动每次都新建驱动与编译，增量性在这里体现不出来。");

    Assert.True(perRun > 0);
  }

  /// <summary>
  ///   增量运行：跑一次后仅追加无关文件再跑一次。
  /// </summary>
  /// <remarks>第二次运行应全部命中缓存，而不是全量重跑 36 个输出。</remarks>
  [Fact]
  public void Models_Generator_Incremental_Run_Duration()
  {
    var first = FirstCompilation();
    var second = SecondCompilation(first);

    // 预热
    var warm = GeneratorTestHost.CreateDriver(trackSteps: true);
    warm = warm.RunGenerators(first);
    warm = warm.RunGenerators(second);

    var coldTotal = TimeSpan.Zero;
    var incrementalTotal = TimeSpan.Zero;
    for (var i = 0; i < Iterations; i++)
    {
      var driver = GeneratorTestHost.CreateDriver(trackSteps: true);

      var coldWatch = Stopwatch.StartNew();
      driver = driver.RunGenerators(first);
      coldWatch.Stop();
      coldTotal += coldWatch.Elapsed;

      var incrementalWatch = Stopwatch.StartNew();
      driver = driver.RunGenerators(second);
      incrementalWatch.Stop();
      incrementalTotal += incrementalWatch.Elapsed;
    }

    var cold = coldTotal.TotalMilliseconds / Iterations;
    var incremental = incrementalTotal.TotalMilliseconds / Iterations;
    var speedup = incremental > 0 ? cold / incremental : 0;

    output.WriteLine($"冷启动（首次）：{cold:F2} ms/次");
    output.WriteLine($"增量（第二次，仅加一个无关文件）：{incremental:F2} ms/次");
    output.WriteLine($"增量相对冷启动加速比：{speedup:F2}×（N={Iterations}）");

    Assert.True(incremental > 0);
  }
}
