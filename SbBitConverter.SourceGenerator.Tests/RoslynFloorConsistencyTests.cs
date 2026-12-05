using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Xunit;
using Xunit.Abstractions;

namespace SbBitConverter.SourceGenerator.Tests;

/// <summary>三层生成器（最新 Roslyn / 4.8 / 4.3）版本事实的一致性守卫。</summary>
/// <remarks>
///   直接读取仓库中的 MSBuild 文件（<see cref="CallerFilePathAttribute" /> 定位仓库根），
///   把 Roslyn 版本在 CPM、兼容层钉版、打包目录三处独立事实上的漂移变成构建期不变量。
/// </remarks>
public class RoslynFloorConsistencyTests(ITestOutputHelper output)
{
  /// <summary>由调用文件路径推导仓库根：调用文件位于 <c>&lt;仓库根&gt;/SbBitConverter.SourceGenerator.Tests/</c>。</summary>
  private static string RepoRoot([CallerFilePath] string thisFile = "")
    => Path.GetDirectoryName(Path.GetDirectoryName(thisFile))!;

  private static string ReadFile(params string[] relativeSegments)
  {
    var path = Path.Combine([RepoRoot(), .. relativeSegments]);
    Assert.True(File.Exists(path), $"未找到文件（仓库结构变化？）：{path}");
    return File.ReadAllText(path);
  }

  private static string Extract(string content, string pattern, string what)
  {
    var match = Regex.Match(content, pattern, RegexOptions.CultureInvariant);
    Assert.True(match.Success, $"未能从文件中解析出{what}；模式：{pattern}");
    return match.Groups[1].Value.Trim();
  }

  private static string CpmVersion(string packageId)
    => Extract(
      ReadFile("Directory.Packages.props"),
      $@"<PackageVersion\s+Include=""{Regex.Escape(packageId)}""\s+Version=""([^""]+)""",
      $"{packageId} 的 PackageVersion");

  private const string MainGeneratorProject = "SbBitConverter.SourceGenerator\\SbBitConverter.SourceGenerator.csproj";
  private const string Gen48Project = "SbBitConverter.SourceGenerator-4.8\\SbBitConverter.SourceGenerator.4.8.csproj";
  private const string Gen43Project = "SbBitConverter.SourceGenerator-4.3\\SbBitConverter.SourceGenerator.4.3.csproj";

  private static readonly string[] GeneratorProjects = [MainGeneratorProject, Gen48Project, Gen43Project];

  [Fact]
  public void Latest_Roslyn_Is_Pinned_In_Cpm()
  {
    var csharpVersion = CpmVersion("Microsoft.CodeAnalysis.CSharp");
    output.WriteLine($"Microsoft.CodeAnalysis.CSharp（最新层）= {csharpVersion}");

    // 必须是 5.x：最新层跟随宿主演进；低于 5 的版本说明 CPM 被误降级
    Assert.Matches(@"^5\.\d+\.\d+$", csharpVersion);

    // 兼容层是下限：最新层不得低于任一兼容层
    var gen48 = Extract(ReadFile(Gen48Project.Split('\\')), @"VersionOverride=""([^""]+)""", "4.8 层 Roslyn 钉版");
    var gen43 = Extract(ReadFile(Gen43Project.Split('\\')), @"VersionOverride=""([^""]+)""", "4.3 层 Roslyn 钉版");

    Assert.Equal("4.8.0", gen48);
    Assert.Equal("4.3.1", gen43);
    Assert.True(Version.Parse(csharpVersion) > Version.Parse(gen48), "最新层 Roslyn 必须高于 4.8 兼容层");
  }

  [Fact]
  public void Compat_Layers_Compile_Shared_Sources()
  {
    // 兼容层只做钉版编译，源码必须链接自主工程；出现独立 .cs 说明产生了分叉拷贝
    foreach (var project in new[] { Gen48Project, Gen43Project })
    {
      var content = ReadFile(project.Split('\\'));
      Assert.Contains(@"<Compile Include=""..\SbBitConverter.SourceGenerator\**\*.cs""", content, StringComparison.Ordinal);
    }
  }

  [Fact]
  public void LangVersion_Floors_Are_Correct()
  {
    // 共享源码保持 C# 11 兼容（4.3 的上限），主工程与 4.8 层可用 12
    Assert.Equal("11", Extract(ReadFile(Gen43Project.Split('\\')), @"<LangVersion>([^<]+)</LangVersion>", "4.3 层 LangVersion"));
    Assert.Equal("12", Extract(ReadFile(Gen48Project.Split('\\')), @"<LangVersion>([^<]+)</LangVersion>", "4.8 层 LangVersion"));
  }

  [Fact]
  public void CodeAnalysisAnalyzers_Is_Explicitly_Referenced()
  {
    var analyzersVersion = CpmVersion("Microsoft.CodeAnalysis.Analyzers");
    output.WriteLine($"Microsoft.CodeAnalysis.Analyzers 钉在 {analyzersVersion}");
    Assert.DoesNotContain("$(", analyzersVersion, StringComparison.Ordinal);

    foreach (var project in GeneratorProjects)
    {
      var content = ReadFile(project.Split('\\'));
      Assert.Contains(
        @"<PackageReference Include=""Microsoft.CodeAnalysis.Analyzers""", content, StringComparison.Ordinal);
    }
  }

  [Fact]
  public void CodeAnalysis_PackageReferences_Do_Not_Carry_Inline_Versions_In_Main_Project()
  {
    // CPM 下 PackageReference 禁止单独带 Version；兼容层的 VersionOverride 是唯一的钉版例外
    var content = ReadFile(MainGeneratorProject.Split('\\'));
    Assert.DoesNotMatch(
      new Regex(@"<PackageReference[^>]*Microsoft\.CodeAnalysis[^>]*\sVersion=", RegexOptions.CultureInvariant),
      content);
  }

  /// <summary>生成器 TFM 必须保持 netstandard2.0 —— 分析器要在 VS（.NET Framework 宿主）中加载。</summary>
  [Fact]
  public void Generator_Projects_Target_NetStandard2_0()
  {
    foreach (var project in GeneratorProjects)
    {
      var content = ReadFile(project.Split('\\'));
      Assert.Contains("<TargetFramework>netstandard2.0</TargetFramework>", content, StringComparison.Ordinal);
    }
  }
}
