using SbBitConverter.SourceGenerator.Tests.Infrastructure;
using Microsoft.CodeAnalysis;
using Xunit;

namespace SbBitConverter.SourceGenerator.Tests;

/// <summary><c>GenerateExtendedApi</c> 开关的行为。</summary>
/// <remarks>关闭时不生成任何扩展成员，打开时生成全部扩展成员；切换开关必须使增量缓存失效，否则产物与源码声明不一致。</remarks>
public class ExtendedApiSwitchTests
{
  private const string OffSource = """
    using Sb.Extensions.System;
    using SbBitConverter.Attributes;

    namespace SwitchProbe
    {
      [SbBitConverterArray(typeof(int), 4)]
      public partial struct OffArray { }
    }
    """;

  private const string OnSource = """
    using Sb.Extensions.System;
    using SbBitConverter.Attributes;

    namespace SwitchProbe
    {
      [SbBitConverterArray(typeof(int), 4, GenerateExtendedApi = true)]
      public partial struct OnArray { }
    }
    """;

  private const string OnStructSource = """
    using System.Runtime.InteropServices;
    using Sb.Extensions.System;
    using SbBitConverter.Attributes;

    namespace SwitchProbe
    {
      [SbBitConverterStruct(GenerateExtendedApi = true)]
      [StructLayout(LayoutKind.Explicit)]
      public partial struct OnStruct
      {
        [FieldOffset(0)] public int I;
      }
    }
    """;

  private static string GeneratedText(string source)
    => string.Join("\n", GeneratorTestHost.RunOnce(source).GeneratedSources().Values);

  [Fact]
  public void Switch_Off_Emits_No_Extended_Members()
  {
    var text = GeneratedText(OffSource);

    Assert.DoesNotContain("TryRead", text, StringComparison.Ordinal);
    Assert.DoesNotContain("TryWriteTo", text, StringComparison.Ordinal);
    Assert.DoesNotContain("ToPooledBytes", text, StringComparison.Ordinal);
    Assert.DoesNotContain("ref struct View", text, StringComparison.Ordinal);
    Assert.DoesNotContain("ReadOnlyView", text, StringComparison.Ordinal);
  }

  [Fact]
  public void Switch_On_Emits_All_Extended_Members_For_Array()
  {
    var text = GeneratedText(OnSource);

    Assert.Contains("public static bool TryRead(ReadOnlySpan<byte> data, out OnArray", text, StringComparison.Ordinal);
    Assert.Contains("public bool TryWriteTo(Span<byte> span", text, StringComparison.Ordinal);
    Assert.Contains("ToPooledBytes", text, StringComparison.Ordinal);
    Assert.Contains("public ref struct View", text, StringComparison.Ordinal);
    Assert.Contains("public readonly ref struct ReadOnlyView", text, StringComparison.Ordinal);
  }

  [Fact]
  public void Switch_On_Emits_Per_Field_View_For_Struct()
  {
    var text = GeneratedText(OnStructSource);

    Assert.Contains("public ref struct View", text, StringComparison.Ordinal);
    Assert.Contains("public readonly ref struct ReadOnlyView", text, StringComparison.Ordinal);
    // 逐字段具名访问器
    Assert.Contains("public int I", text, StringComparison.Ordinal);
  }

  /// <summary>开关是模型 record 的成员，切换它必须使增量缓存失效。</summary>
  /// <remarks>若漏进缓存键，改了开关却不重新生成，产物会与源码声明不一致。</remarks>
  [Fact]
  public void Toggling_Switch_Invalidates_Transform_Cache()
  {
    var off = GeneratorTestHost.CreateCompilation(OffSource, "SwitchAsm");
    var on = GeneratorTestHost.CreateCompilation(OnSource, "SwitchAsm");

    var driver = GeneratorTestHost.CreateDriver(trackSteps: true);
    driver = driver.RunGenerators(off);
    driver = driver.RunGenerators(on);

    var tracked = driver.GetRunResult().Results
      .SelectMany(static r => r.TrackedSteps)
      .ToDictionary(static kv => kv.Key, static kv => kv.Value, StringComparer.Ordinal);

    Assert.True(tracked.ContainsKey("ArrayModel"), "未找到 ArrayModel 跟踪步骤");

    // 开关变化后模型必然不同，不应全部命中缓存。
    var cached = tracked["ArrayModel"].SelectMany(static s => s.Outputs)
      .Count(static o => o.Reason == IncrementalStepRunReason.Cached);

    Assert.Equal(0, cached);
  }

  /// <summary>开关本身不改变生成器的诊断行为。</summary>
  [Fact]
  public void Switch_Does_Not_Produce_Generator_Errors()
  {
    Assert.Empty(GeneratorTestHost.RunOnce(OnSource).GeneratorDiagnostics()
      .Where(static d => d.Severity == DiagnosticSeverity.Error));
    Assert.Empty(GeneratorTestHost.RunOnce(OnStructSource).GeneratorDiagnostics()
      .Where(static d => d.Severity == DiagnosticSeverity.Error));
  }
}
