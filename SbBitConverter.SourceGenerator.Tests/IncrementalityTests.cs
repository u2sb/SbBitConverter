using SbBitConverter.SourceGenerator.Tests.Infrastructure;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;
using Xunit.Abstractions;

namespace SbBitConverter.SourceGenerator.Tests;

/// <summary>增量性测试：编辑与本生成器无关的文件后，自身步骤不应重跑。</summary>
/// <remarks>期望步骤状态为 <see cref="IncrementalStepRunReason.Cached" /> 或 <see cref="IncrementalStepRunReason.Unchanged" />。</remarks>
public class IncrementalityTests(ITestOutputHelper output)
{
  /// <summary>本生成器自己的跟踪步骤名。</summary>
  /// <remarks>其余键（<c>Compilation</c>、<c>compilationAndGroupedNodes_ForAttributeWithMetadataName</c> 等）属 Roslyn 内部管线，不作为检查对象。刻意写成字面量：跟踪名被改名时测试会以未找到跟踪步骤失败，而不是静默漏测。</remarks>
  private static readonly string[] OwnedStepNames =
  [
    "PointerSize",
    "ArrayModel",
    "StructModel",
    "SourceOutput"
  ];

  private const string UnrelatedFile = """
    namespace Unrelated.Added
    {
      internal sealed class AddedLater
      {
        public static int Value => 42;
      }
    }
    """;

  /// <summary>跑两次驱动：第二次仅追加一个与本生成器无关的语法树。</summary>
  private static GeneratorDriver RunTwiceWithUnrelatedEdit(out CSharpCompilation second)
  {
    var first = GeneratorTestHost.CreateCompilation(GeneratorTestHost.ModelsSource, "IncrAsm1");
    second = first.AddSyntaxTrees(CSharpSyntaxTree.ParseText(
      UnrelatedFile, new CSharpParseOptions(LanguageVersion.Preview)));

    var driver = GeneratorTestHost.CreateDriver(trackSteps: true);
    driver = driver.RunGenerators(first);
    driver = driver.RunGenerators(second);
    return driver;
  }

  /// <summary>列出本生成器自身步骤中的非缓存输出（步骤名 + 原因）。</summary>
  private static List<string> FindNonCachedOwnedOutputs(GeneratorDriver driver)
  {
    var tracked = driver.GetRunResult().Results
      .SelectMany(static r => r.TrackedSteps)
      .ToDictionary(static kv => kv.Key, static kv => kv.Value, StringComparer.Ordinal);

    var offenders = new List<string>();
    foreach (var name in OwnedStepNames)
    {
      Assert.True(tracked.ContainsKey(name),
        $"未找到跟踪步骤「{name}」—— 跟踪名被改名，或该步骤已从 pipeline 中移除。当前键：{string.Join(", ", tracked.Keys.OrderBy(static k => k, StringComparer.Ordinal))}");

      foreach (var (value, reason) in tracked[name].SelectMany(static s => s.Outputs))
      {
        if (reason is IncrementalStepRunReason.Cached or IncrementalStepRunReason.Unchanged)
        {
          continue;
        }

        offenders.Add($"{name}: {reason} ({value?.GetType().Name})");
      }
    }

    return offenders;
  }

  /// <summary>报告全部跟踪步骤（含 Roslyn 内部），便于排查。</summary>
  [Fact]
  public void Dump_TrackedSteps_Second_Run()
  {
    var driver = RunTwiceWithUnrelatedEdit(out _);
    var result = driver.GetRunResult();

    foreach (var gen in result.Results)
    {
      output.WriteLine($"生成器：{gen.Generator.GetGeneratorType().Name}");
      output.WriteLine($"  TrackedSteps 键数：{gen.TrackedSteps.Count}");

      foreach (var (name, steps) in gen.TrackedSteps.OrderBy(static kv => kv.Key, StringComparer.Ordinal))
      {
        var reasons = steps
          .SelectMany(static s => s.Outputs)
          .GroupBy(static o => o.Reason)
          .OrderBy(static g => g.Key.ToString(), StringComparer.Ordinal)
          .Select(static g => $"{g.Key}×{g.Count()}");
        var sampleType = steps.SelectMany(static s => s.Outputs).FirstOrDefault().Value?.GetType().Name ?? "<null>";
        output.WriteLine($"    {name,-56} steps={steps.Length,-4} reasons=[{string.Join(", ", reasons)}] 值类型={sampleType}");
      }
    }

    Assert.NotEmpty(result.Results);
  }

  /// <summary>改一个无关文件后，生成器的建模与发射步骤必须全部 Cached 或 Unchanged。</summary>
  /// <remarks>关键步骤包括 <c>ArrayModel</c>、<c>StructModel</c>、<c>SourceOutput</c> 与 <c>PointerSize</c>。</remarks>
  [Fact]
  public void Unrelated_Edit_Keeps_Struct_Transform_Cached()
  {
    var driver = RunTwiceWithUnrelatedEdit(out _);
    var offenders = FindNonCachedOwnedOutputs(driver);

    foreach (var offender in offenders.Take(40))
    {
      output.WriteLine("非缓存步骤：" + offender);
    }

    Assert.Empty(offenders);
  }

  /// <summary>量化基线：本生成器自身步骤中的非缓存输出数为 0。</summary>
  /// <remarks>36 份生成产物全部命中缓存。</remarks>
  [Fact]
  public void NonCached_Output_Count_Is_Zero()
  {
    var driver = RunTwiceWithUnrelatedEdit(out _);
    var offenders = FindNonCachedOwnedOutputs(driver);
    var generated = driver.GeneratedSources().Count;

    output.WriteLine($"非缓存输出数：{offenders.Count}（生成产物 {generated} 份）");
    output.WriteLine("重构前 = 36（全部 Modified）→ 目标 = 0");

    Assert.Equal(36, generated);
    Assert.Empty(offenders);
  }
}
