using SbBitConverter.SourceGenerator.Tests.Infrastructure;
using Microsoft.CodeAnalysis;
using Xunit;

namespace SbBitConverter.SourceGenerator.Tests;

/// <summary>诊断与隔离行为的测试：畸形特性、成员冲突与诊断登记一致性。</summary>
public class GeneratorFixDiagnosticTests
{
  private const string Header =
    "using System;\nusing System.Runtime.InteropServices;\nusing Sb.Extensions.System;\nusing SbBitConverter.Attributes;\n";

  // 畸形特性不拖垮整次生成

  [Fact]
  public void Malformed_FieldOffset_Does_Not_Drop_Other_Types()
  {
    // 安全读取特性参数并由 Guarded 隔离：坏类型最多报 003，同编译中的正常类型照常生成。
    const string body = """
      namespace Probe
      {
        [SbBitConverterStruct]
        [StructLayout(LayoutKind.Explicit, Size = 4)]
        public partial struct Bad
        {
          [FieldOffset] public int A;
        }

        [SbBitConverterArray(typeof(int), 4)]
        public partial struct Good { }
      }
      """;

    var driver = GeneratorTestHost.RunOnce(Header + body);
    var generated = driver.GeneratedSources();

    Assert.True(generated.ContainsKey("Probe_Good_SbBitConverterArray.g.cs"),
      "同编译中的正常类型必须照常生成；实际：" + string.Join(", ", generated.Keys));
    Assert.DoesNotContain(driver.GeneratorDiagnostics(), static d => d.Id == "SBBIT0013");
  }

  // 成员冲突

  [Fact]
  public void User_Length_Member_Is_014()
  {
    const string body = """
      namespace Probe
      {
        [SbBitConverterArray(typeof(int), 4)]
        public partial struct S
        {
          public int Length => 4;
        }
      }
      """;

    var driver = GeneratorTestHost.RunOnce(Header + body);
    var hit = Assert.Single(driver.GeneratorDiagnostics(), static d => d.Id == "SBBIT0014");
    Assert.Equal(DiagnosticSeverity.Error, hit.Severity);
    Assert.Contains("Length", hit.GetMessage(), StringComparison.Ordinal);
    Assert.Empty(driver.GeneratedSources());
  }

  [Fact]
  public void User_WriteTo_Is_014()
  {
    const string body = """
      namespace Probe
      {
        [SbBitConverterStruct]
        [StructLayout(LayoutKind.Explicit, Size = 4)]
        public partial struct S
        {
          [FieldOffset(0)] public int A;
          public void WriteTo(Span<byte> span) { }
        }
      }
      """;

    var driver = GeneratorTestHost.RunOnce(Header + body);
    Assert.Contains(driver.GeneratorDiagnostics(), static d => d.Id == "SBBIT0014");
    Assert.Empty(driver.GeneratedSources());
  }

  [Fact]
  public void View_Internal_Fields_Are_Renamed_To_Avoid_Value_Field_Collision()
  {
    // 重构前 View 内部 private Span<byte> _buffer / _mode 会与用户同名字段撞 CS0102 / CS0229。
    const string body = """
      namespace Probe
      {
        [SbBitConverterStruct(GenerateExtendedApi = true)]
        [StructLayout(LayoutKind.Explicit, Size = 8)]
        public partial struct S
        {
          [FieldOffset(0)] public int _buffer;
          [FieldOffset(4)] public int _mode;
        }
      }
      """;

    var errors = GeneratorTestHost.CompileWithGenerated(Header + body).Errors();
    Assert.True(errors.Length == 0,
      "生成代码存在编译错误：" + string.Join("\n", errors.Select(static e => e.ToString())));

    var text = string.Join("\n", GeneratorTestHost.RunOnce(Header + body).GeneratedSources().Values);
    Assert.Contains("private Span<byte> __buffer;", text, StringComparison.Ordinal);
    Assert.Contains("private readonly", text, StringComparison.Ordinal);
  }

  // 诊断登记一致性（013/014/015）

  [Theory]
  [InlineData("SBBIT0013", DiagnosticSeverity.Error)]
  [InlineData("SBBIT0014", DiagnosticSeverity.Error)]
  [InlineData("SBBIT0015", DiagnosticSeverity.Info)]
  public void New_Descriptors_Are_Registered(string id, DiagnosticSeverity severity)
  {
    var descriptor = typeof(DiagnosticDescriptors)
      .GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic
                                                    | System.Reflection.BindingFlags.Static)
      .Select(static f => f.GetValue(null))
      .OfType<DiagnosticDescriptor>()
      .SingleOrDefault(d => d.Id == id);

    Assert.NotNull(descriptor);
    Assert.Equal(severity, descriptor!.DefaultSeverity);
    Assert.True(descriptor.HelpLinkUri.EndsWith("#" + id.ToLowerInvariant(), StringComparison.Ordinal),
      "helpLinkUri 未指向 docs 锚点：" + descriptor.HelpLinkUri);
  }
}
