using SbBitConverter.SourceGenerator.Tests.Infrastructure;

namespace SbBitConverter.SourceGenerator.Tests;

/// <summary>
///   三分支等价性测试：最新 Roslyn / 4.8 / 4.3 三个生成器构建对同一输入必须产出完全一致的代码。
/// </summary>
public class BranchEquivalenceTests
{
  private static void AssertIdentical(GeneratorTestHost.GeneratorBranch left, GeneratorTestHost.GeneratorBranch right, string source)
  {
    var leftOutput = GeneratorTestHost.RunOnce(left, source).GeneratedSources();
    var rightOutput = GeneratorTestHost.RunOnce(right, source).GeneratedSources();

    Assert.Equal(leftOutput.Keys, rightOutput.Keys);

    foreach (var (name, text) in leftOutput)
    {
      Assert.True(rightOutput.TryGetValue(name, out var other), $"{right} 分支缺少生成文件：{name}");
      Assert.True(text == other, $"两分支产物不一致：{name}");
    }
  }

  [Fact]
  public void Three_Branches_Produce_Identical_Output_For_Models()
  {
    AssertIdentical(GeneratorTestHost.GeneratorBranch.Latest, GeneratorTestHost.GeneratorBranch.Roslyn48, GeneratorTestHost.ModelsSource);
    AssertIdentical(GeneratorTestHost.GeneratorBranch.Latest, GeneratorTestHost.GeneratorBranch.Roslyn43, GeneratorTestHost.ModelsSource);
  }

  [Fact]
  public void Three_Branches_Produce_Identical_Output_For_DataSheet()
  {
    AssertIdentical(GeneratorTestHost.GeneratorBranch.Latest, GeneratorTestHost.GeneratorBranch.Roslyn48, GeneratorTestHost.DataSheetFrameSource);
    AssertIdentical(GeneratorTestHost.GeneratorBranch.Latest, GeneratorTestHost.GeneratorBranch.Roslyn43, GeneratorTestHost.DataSheetFrameSource);
  }
}
