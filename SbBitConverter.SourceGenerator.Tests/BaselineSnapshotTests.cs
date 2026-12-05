using SbBitConverter.SourceGenerator.Tests.Infrastructure;
using Microsoft.CodeAnalysis;
using Xunit;
using Xunit.Abstractions;

namespace SbBitConverter.SourceGenerator.Tests;

/// <summary>生成产物必须与提交的基线逐字节一致。</summary>
/// <remarks>基线来自对 <c>SbBitConverter.Tests</c> 的共享模型与 <c>SbBitConverter.SourceGenerator.Tests/Models</c> 的硬件帧模型，以 <c>-p:EmitCompilerGeneratedFiles=true</c> 构建后导出的产物。</remarks>
public class BaselineSnapshotTests(ITestOutputHelper output)
{
  private static string[] ModelBaselineNames()
    => [.. GeneratorTestHost.ReadBaselines().Keys
      .Where(static n => n.StartsWith("SbBitConverter.Tests.Models_", StringComparison.Ordinal))];

  private static string[] DataSheetBaselineNames()
    => [.. GeneratorTestHost.ReadBaselines().Keys
      .Where(static n => n.StartsWith("SbBitConverter.SourceGenerator.Tests.Models.DataSheet_", StringComparison.Ordinal))];

  /// <summary>Models.cs 的 37 份产物基线</summary>
  public static TheoryData<string> ModelBaselines()
  {
    var data = new TheoryData<string>();
    foreach (var name in ModelBaselineNames()) data.Add(name);
    return data;
  }

  /// <summary>DataSheetFrame.cs 的 7 份产物基线</summary>
  public static TheoryData<string> DataSheetBaselines()
  {
    var data = new TheoryData<string>();
    foreach (var name in DataSheetBaselineNames()) data.Add(name);
    return data;
  }

  [Fact]
  public void Models_With_Generated_Source_Compiles_Without_Errors()
    => AssertCompiles("Models.cs", GeneratorTestHost.ModelsSource);

  [Fact]
  public void DataSheetFrame_With_Generated_Source_Compiles_Without_Errors()
    => AssertCompiles("DataSheetFrame.cs", GeneratorTestHost.DataSheetFrameSource);

  /// <summary>
  ///   「源码 + 生成代码」必须零编译错误，用于捕获生成代码引用了不存在的成员这类问题。
  /// </summary>
  private void AssertCompiles(string label, string source)
  {
    var errors = GeneratorTestHost.CompileWithGenerated(source).Errors();

    output.WriteLine($"{label}（含生成代码）编译错误数：{errors.Length}");
    foreach (var e in errors.Take(30))
    {
      output.WriteLine($"  {e.Id} {e.GetMessage()} @ {e.Location.GetLineSpan().StartLinePosition}");
    }

    Assert.Empty(errors);
  }

  [Fact]
  public void Models_Generated_Source_Has_No_Generator_Errors()
  {
    var driver = GeneratorTestHost.RunOnce(GeneratorTestHost.ModelsSource);
    var diagnostics = driver.GeneratorDiagnostics();

    foreach (var d in diagnostics) output.WriteLine($"{d.Severity} {d.Id}: {d.GetMessage()}");

    Assert.DoesNotContain(diagnostics, d => d.Severity == DiagnosticSeverity.Error);
  }

  [Fact]
  public void Models_HintNames_Match_Baseline_Set()
  {
    var generated = GeneratorTestHost.RunOnce(GeneratorTestHost.ModelsSource).GeneratedSources();
    var expected = ModelBaselineNames().OrderBy(static n => n, StringComparer.Ordinal).ToArray();

    output.WriteLine($"生成 {generated.Count} 份，基线 {expected.Length} 份");

    Assert.Equal(expected, generated.Keys.ToArray());
  }

  [Fact]
  public void DataSheet_HintNames_Match_Baseline_Set()
  {
    var generated = GeneratorTestHost.RunOnce(GeneratorTestHost.DataSheetFrameSource).GeneratedSources();
    var expected = DataSheetBaselineNames().OrderBy(static n => n, StringComparer.Ordinal).ToArray();

    output.WriteLine($"生成 {generated.Count} 份，基线 {expected.Length} 份");

    Assert.Equal(expected, generated.Keys.ToArray());
  }

  [Theory]
  [MemberData(nameof(ModelBaselines))]
  public void Models_Generated_Source_Matches_Baseline(string hintName)
  {
    var generated = GeneratorTestHost.RunOnce(GeneratorTestHost.ModelsSource).GeneratedSources();

    Assert.True(generated.ContainsKey(hintName), $"未生成 hintName={hintName}");
    AssertTextEqual(GeneratorTestHost.ReadBaselines()[hintName], generated[hintName], hintName);
  }

  [Theory]
  [MemberData(nameof(DataSheetBaselines))]
  public void DataSheet_Generated_Source_Matches_Baseline(string hintName)
  {
    var generated = GeneratorTestHost.RunOnce(GeneratorTestHost.DataSheetFrameSource).GeneratedSources();

    Assert.True(generated.ContainsKey(hintName), $"未生成 hintName={hintName}");
    AssertTextEqual(GeneratorTestHost.ReadBaselines()[hintName], generated[hintName], hintName);
  }

  private void AssertTextEqual(string expected, string actual, string hintName)
  {
    // 行尾归一化后再比较：生成文本来自 StringBuilder.AppendLine，行尾是本机
    // Environment.NewLine（Windows = CRLF）；而基线受 .gitattributes 的 `* text=auto eol=lf`
    // 管控，在全新克隆 / Linux CI 上会检出为 LF。不归一就会「本地绿、CI 红」。
    var expectedNormalized = expected.Replace("\r\n", "\n").Replace('\r', '\n');
    var actualNormalized = actual.Replace("\r\n", "\n").Replace('\r', '\n');

    if (string.Equals(expectedNormalized, actualNormalized, StringComparison.Ordinal)) return;

    // 快照再生开关：设置 `REGEN_BASELINES=1` 时把实际产物写回仓库内的 Baselines/ 并直接返回；去掉环境变量复跑即为逐字节校验。
    if (Environment.GetEnvironmentVariable("REGEN_BASELINES") == "1")
    {
      var sourceBaselineDirectory = FindSourceBaselineDirectory();
      if (sourceBaselineDirectory is not null)
      {
        File.WriteAllText(Path.Combine(sourceBaselineDirectory, hintName), actualNormalized);
        output.WriteLine($"已重生成基线：{hintName}");
        return;
      }
    }

    var expectedLines = expectedNormalized.Split('\n');
    var actualLines = actualNormalized.Split('\n');
    var firstDiff = -1;
    for (var i = 0; i < Math.Max(expectedLines.Length, actualLines.Length); i++)
    {
      var e = i < expectedLines.Length ? expectedLines[i] : "<EOF>";
      var a = i < actualLines.Length ? actualLines[i] : "<EOF>";
      if (string.Equals(e, a, StringComparison.Ordinal)) continue;
      firstDiff = i;
      output.WriteLine($"{hintName} 首个差异在第 {i + 1} 行：");
      output.WriteLine($"  基线: {e}");
      output.WriteLine($"  实际: {a}");
      break;
    }

    Assert.Fail($"{hintName} 与基线不一致（基线 {expectedLines.Length} 行 / 实际 {actualLines.Length} 行，首个差异行 {firstDiff + 1}）");
  }

  /// <summary>从测试输出目录向上找到仓库内 <c>SbBitConverter.SourceGenerator.Tests/Baselines</c>。</summary>
  private static string? FindSourceBaselineDirectory()
  {
    var directory = new DirectoryInfo(AppContext.BaseDirectory);
    while (directory is not null)
    {
      if (string.Equals(directory.Name, "SbBitConverter.SourceGenerator.Tests", StringComparison.Ordinal))
      {
        var candidate = Path.Combine(directory.FullName, "Baselines");
        if (Directory.Exists(candidate))
        {
          return candidate;
        }
      }

      directory = directory.Parent;
    }

    return null;
  }
}
