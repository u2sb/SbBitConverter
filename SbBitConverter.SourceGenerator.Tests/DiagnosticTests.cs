using SbBitConverter.SourceGenerator.Tests.Infrastructure;
using Microsoft.CodeAnalysis;
using Xunit;
using Xunit.Abstractions;

namespace SbBitConverter.SourceGenerator.Tests;

/// <summary>诊断规则的行为测试。</summary>
/// <remarks>覆盖三类约束：合法用法不误报；诊断不影响生成代码；SBBIT0004 报错且不生成，非法参数下不产出不可用容器。</remarks>
public class DiagnosticTests(ITestOutputHelper output)
{
  private const string Header = "using System.Runtime.InteropServices;\nusing Sb.Extensions.System;\nusing SbBitConverter.Attributes;\n";

  private static Diagnostic[] DiagnosticsOf(string body)
    => [.. GeneratorTestHost.RunOnce(Header + body).GeneratorDiagnostics()];

  private static string[] IdsOf(string body)
    => [.. DiagnosticsOf(body).Select(static d => d.Id).Distinct().OrderBy(static id => id, StringComparer.Ordinal)];

  private static string TextOf(string body)
    => string.Join("\n", GeneratorTestHost.RunOnce(Header + body).GeneratedSources().Values);

  // SBBIT0001：char / bool 宽度陷阱

  [Theory]
  [InlineData("char")]
  [InlineData("bool")]
  public void Char_And_Bool_Element_Types_Warn(string elementType)
  {
    var body = $$"""
      namespace Probe
      {
        [SbBitConverterArray(typeof({{elementType}}), 4)]
        public partial struct Trap { }
      }
      """;

    var diagnostics = DiagnosticsOf(body);

    var hit = Assert.Single(diagnostics, static d => d.Id == "SBBIT0001");
    Assert.Equal(DiagnosticSeverity.Info, hit.Severity);
    Assert.Contains(elementType, hit.GetMessage(), StringComparison.Ordinal);
  }

  [Theory]
  [InlineData("byte")]
  [InlineData("sbyte")]
  [InlineData("short")]
  [InlineData("ushort")]
  [InlineData("int")]
  [InlineData("uint")]
  [InlineData("long")]
  [InlineData("ulong")]
  [InlineData("float")]
  [InlineData("double")]
  public void Explicitly_Sized_Element_Types_Do_Not_Warn(string elementType)
  {
    var body = $$"""
      namespace Probe
      {
        [SbBitConverterArray(typeof({{elementType}}), 4)]
        public partial struct Fine { }
      }
      """;

    Assert.DoesNotContain(DiagnosticsOf(body), static d => d.Id == "SBBIT0001");
  }

  // SBBIT0002：字段尺寸不可用

  [Fact]
  public void Reference_Type_Field_Warns_And_Is_Skipped()
  {
    var body = """
      namespace Probe
      {
        [SbBitConverterStruct]
        [StructLayout(LayoutKind.Explicit)]
        public partial struct Bad
        {
          [FieldOffset(0)] public int Ok;
          [FieldOffset(4)] public string Bad;
        }
      }
      """;

    var diagnostics = DiagnosticsOf(body);
    Assert.Single(diagnostics, static d => d.Id == "SBBIT0002");

    // 该字段被跳过：不出现其名字，但其他字段照常生成
    var text = TextOf(body);
    Assert.Contains("this.Ok", text, StringComparison.Ordinal);
    Assert.DoesNotContain("this.Bad", text, StringComparison.Ordinal);
  }

  [Fact]
  public void Decimal_Field_Warns_Size_Not_Supported()
  {
    var body = """
      namespace Probe
      {
        [SbBitConverterStruct]
        [StructLayout(LayoutKind.Explicit)]
        public partial struct Bad
        {
          [FieldOffset(0)] public decimal Money;
        }
      }
      """;

    var hit = Assert.Single(DiagnosticsOf(body), static d => d.Id == "SBBIT0002");
    Assert.Contains("16", hit.GetMessage(), StringComparison.Ordinal);
  }

  [Fact]
  public void Custom_Struct_Field_With_Size_Zero_Does_Not_Warn()
  {
    // 尺寸 0 = 用 Unsafe.SizeOf<T>()，是合法路径
    var body = """
      namespace Probe
      {
        [SbBitConverterStruct]
        [StructLayout(LayoutKind.Explicit)]
        public partial struct Outer
        {
          [FieldOffset(0)] public Inner Value;
        }

        [SbBitConverterStruct]
        [StructLayout(LayoutKind.Explicit)]
        public partial struct Inner
        {
          [FieldOffset(0)] public int I;
        }
      }
      """;

    Assert.DoesNotContain(DiagnosticsOf(body), static d => d.Id == "SBBIT0002");
  }

  // SBBIT0003：无 FieldOffset 字段

  [Fact]
  public void Struct_Without_FieldOffset_Warns_And_Generates_Nothing()
  {
    var body = """
      namespace Probe
      {
        [SbBitConverterStruct]
        public partial struct Empty
        {
          public int NotSerialized;
        }
      }
      """;

    var driver = GeneratorTestHost.RunOnce(Header + body);
    var hit = Assert.Single(driver.GeneratorDiagnostics(), static d => d.Id == "SBBIT0003");
    Assert.Equal(DiagnosticSeverity.Info, hit.Severity);

    Assert.Empty(driver.GeneratedSources());
  }

  // SBBIT0004：Length / ElementSize 非法

  [Theory]
  [InlineData("typeof(int), 0")]
  [InlineData("typeof(int), -1")]
  public void Invalid_Length_Is_Error_And_Generates_Nothing(string args)
  {
    var body = $$"""
      namespace Probe
      {
        [SbBitConverterArray({{args}})]
        public partial struct Broken { }
      }
      """;

    var driver = GeneratorTestHost.RunOnce(Header + body);
    var hit = Assert.Single(driver.GeneratorDiagnostics(), static d => d.Id == "SBBIT0004");

    Assert.Equal(DiagnosticSeverity.Error, hit.Severity);
    Assert.Empty(driver.GeneratedSources());
  }

  [Fact]
  public void Negative_ElementSize_Is_Error()
  {
    var body = """
      namespace Probe
      {
        [SbBitConverterArray(typeof(int), 4, ElementSize = -4)]
        public partial struct Broken { }
      }
      """;

    Assert.Equal(DiagnosticSeverity.Error,
      Assert.Single(DiagnosticsOf(body), static d => d.Id == "SBBIT0004").Severity);
  }

  // SBBIT0005：decimal + 非默认模式

  [Fact]
  public void Decimal_With_NonDefault_Mode_Warns()
  {
    var body = """
      namespace Probe
      {
        [SbBitConverterArray(typeof(decimal), 2, BigAndSmallEndianEncodingMode.ABCD)]
        public partial struct Odd { }
      }
      """;

    var hit = Assert.Single(DiagnosticsOf(body), static d => d.Id == "SBBIT0005");
    Assert.Contains("ABCD", hit.GetMessage(), StringComparison.Ordinal);
  }

  [Fact]
  public void Decimal_With_Default_Mode_Does_Not_Warn()
  {
    var body = """
      namespace Probe
      {
        [SbBitConverterArray(typeof(decimal), 2)]
        public partial struct Fine { }
      }
      """;

    Assert.DoesNotContain(DiagnosticsOf(body), static d => d.Id == "SBBIT0005");
  }

  // 诊断不改产物 + 现有模型的诊断基线

  [Fact]
  public void Diagnostics_Do_Not_Change_Generated_Source()
  {
    // 用「同为 2 字节、但一个告警一个不告警」的两个元素类型做对照：
    // char 触发 SBBIT0001、ushort 不触发，两者元素尺寸与长度相同，
    // 故把元素类型名归一后生成代码必须完全一致 —— 证明诊断不扰动产物。
    var charBody = """
      namespace Probe
      {
        [SbBitConverterArray(typeof(char), 4)]
        public partial struct Probe4 { }
      }
      """;
    var ushortBody = charBody.Replace("typeof(char)", "typeof(ushort)", StringComparison.Ordinal);

    Assert.Contains(DiagnosticsOf(charBody), static d => d.Id == "SBBIT0001");
    Assert.DoesNotContain(DiagnosticsOf(ushortBody), static d => d.Id == "SBBIT0001");

    var charText = TextOf(charBody).Replace("char", "T", StringComparison.Ordinal);
    var ushortText = TextOf(ushortBody).Replace("ushort", "T", StringComparison.Ordinal);

    Assert.Equal(ushortText, charText);
  }

  /// <summary><c>Models.cs</c> 的诊断基线。</summary>
  /// <remarks>恰好 3 条 SBBIT0001：<c>Bool8</c>、<c>Char8</c>（数组元素）与 <c>MixedStruct.Flag</c>（结构体字段）。失败说明模型或诊断规则发生变化，需人工确认。</remarks>
  [Fact]
  public void Models_Source_Diagnostic_Baseline()
  {
    var diagnostics = GeneratorTestHost.RunOnce(GeneratorTestHost.ModelsSource).GeneratorDiagnostics();

    foreach (var d in diagnostics)
    {
      output.WriteLine($"{d.Id} [{d.Severity}] {d.GetMessage()}");
    }

    var byId = diagnostics.GroupBy(static d => d.Id).ToDictionary(static g => g.Key, static g => g.Count());
    Assert.Equal(3, byId.GetValueOrDefault("SBBIT0001")); // Bool8 + Char8（元素）+ MixedStruct.Flag（字段）
    Assert.Equal(0, byId.GetValueOrDefault("SBBIT0002"));
    Assert.Equal(0, byId.GetValueOrDefault("SBBIT0003"));
    Assert.Equal(0, byId.GetValueOrDefault("SBBIT0004"));
    Assert.Equal(0, byId.GetValueOrDefault("SBBIT0005"));

    // 006~012 全部为 Error 级：仓库自身的模型必须一条都不触发（它们是越界/幽灵类型的防线）
    Assert.Equal(0, byId.GetValueOrDefault("SBBIT0006"));
    Assert.Equal(0, byId.GetValueOrDefault("SBBIT0007"));
    Assert.Equal(0, byId.GetValueOrDefault("SBBIT0008"));
    Assert.Equal(0, byId.GetValueOrDefault("SBBIT0009"));
    Assert.Equal(0, byId.GetValueOrDefault("SBBIT0010"));
    Assert.Equal(0, byId.GetValueOrDefault("SBBIT0011"));
    Assert.Equal(0, byId.GetValueOrDefault("SBBIT0012"));
    Assert.Equal(0, byId.GetValueOrDefault("SBBIT0016"));

    Assert.Empty(diagnostics.Where(static d => d.Severity == DiagnosticSeverity.Error));
  }

  [Fact]
  public void DataSheet_Source_Produces_No_Diagnostics()
  {
    // §18.3 的纪律要求协议帧只用显式定长类型；此处确认 HyRobotLibrarys 的帧定义是干净的
    Assert.Empty(GeneratorTestHost.RunOnce(GeneratorTestHost.DataSheetFrameSource).GeneratorDiagnostics());
  }

  // SBBIT0006~012：尺寸语义与生成目标的合法性（全部 Error，且不生成产物）。
  // ElementSize 推断为 0 时若不报诊断，[StructLayout(Size = 0)] 会被 CLR 当作未指定，
  // 容器只有单元素大小而读写按 Length 个元素推进，会造成栈缓冲区溢出（0xC0000409）。

  private const string CustomStruct = "public struct CustomElem { public int A; public int B; }";

  // ── SBBIT0006：元素尺寸无法推断 ──

  [Fact]
  public void Uninferrable_Element_Size_Is_Error_And_Generates_Nothing()
  {
    var body = $$"""
      namespace Probe
      {
        {{CustomStruct}}

        [SbBitConverterArray(typeof(CustomElem), 3)]
        public partial struct Broken { }
      }
      """;

    var driver = GeneratorTestHost.RunOnce(Header + body);
    var hit = Assert.Single(driver.GeneratorDiagnostics(), static d => d.Id == "SBBIT0006");

    Assert.Equal(DiagnosticSeverity.Error, hit.Severity);
    Assert.Empty(driver.GeneratedSources());
  }

  [Fact]
  public void Explicit_ElementSize_On_Custom_Element_Does_Not_Warn()
  {
    // 自定义元素显式指定 ElementSize 时不报 006/007。
    var body = $$"""
      namespace Probe
      {
        {{CustomStruct}}

        [SbBitConverterArray(typeof(CustomElem), 3, ElementSize = 8)]
        public partial struct Fine { }
      }
      """;

    Assert.DoesNotContain(DiagnosticsOf(body), static d => d.Id is "SBBIT0006" or "SBBIT0007");
  }

  // ── SBBIT0007：ElementSize 与实际尺寸不一致 ──

  [Fact]
  public void ElementSize_Mismatch_Is_Error()
  {
    var body = """
      namespace Probe
      {
        [SbBitConverterArray(typeof(int), 4, ElementSize = 8)]
        public partial struct Broken { }
      }
      """;

    var hit = Assert.Single(DiagnosticsOf(body), static d => d.Id == "SBBIT0007");
    Assert.Equal(DiagnosticSeverity.Error, hit.Severity);
    Assert.Contains("ElementSize = 8", hit.GetMessage(), StringComparison.Ordinal);
    Assert.Contains("实际尺寸是 4", hit.GetMessage(), StringComparison.Ordinal);
  }

  [Fact]
  public void Matching_ElementSize_Does_Not_Warn()
  {
    var body = """
      namespace Probe
      {
        [SbBitConverterArray(typeof(int), 4, ElementSize = 4)]
        public partial struct Fine { }
      }
      """;

    Assert.DoesNotContain(DiagnosticsOf(body), static d => d.Id == "SBBIT0007");
  }

  // ── SBBIT0008：元素类型不是 unmanaged ──

  [Theory]
  [InlineData("string")]
  [InlineData("object")]
  [InlineData("int[]")]
  public void NonUnmanaged_Element_Type_Is_Error(string elementType)
  {
    var body = $$"""
      namespace Probe
      {
        [SbBitConverterArray(typeof({{elementType}}), 4)]
        public partial struct Broken { }
      }
      """;

    var driver = GeneratorTestHost.RunOnce(Header + body);
    var hit = Assert.Single(driver.GeneratorDiagnostics(), static d => d.Id == "SBBIT0008");

    Assert.Equal(DiagnosticSeverity.Error, hit.Severity);
    Assert.Empty(driver.GeneratedSources());
  }

  // ── SBBIT0009：Length × ElementSize 溢出 ──

  [Fact]
  public void Total_Size_Overflow_Is_Error()
  {
    // 4 × 2^30 = 2^32，回绕为 0 —— 与 006 同型的越界容器
    var body = """
      namespace Probe
      {
        [SbBitConverterArray(typeof(int), 1073741824)]
        public partial struct Broken { }
      }
      """;

    var driver = GeneratorTestHost.RunOnce(Header + body);
    var hit = Assert.Single(driver.GeneratorDiagnostics(), static d => d.Id == "SBBIT0009");

    Assert.Equal(DiagnosticSeverity.Error, hit.Severity);
    Assert.Empty(driver.GeneratedSources());
  }

  // ── SBBIT0010：目标类型形状不受支持 ──

  [Theory]
  [InlineData("public partial struct Generic<T> { }", "泛型")]
  [InlineData("public ref partial struct RefLike { }", "ref struct")]
  [InlineData("public struct NotPartial { }", "partial")]
  public void Unsupported_Target_Shape_Is_Error(string declaration, string expectedReasonFragment)
  {
    var body = $$"""
      namespace Probe
      {
        [SbBitConverterArray(typeof(int), 4)]
        {{declaration}}
      }
      """;

    var driver = GeneratorTestHost.RunOnce(Header + body);
    var hit = Assert.Single(driver.GeneratorDiagnostics(), static d => d.Id == "SBBIT0010");

    Assert.Equal(DiagnosticSeverity.Error, hit.Severity);
    Assert.Contains(expectedReasonFragment, hit.GetMessage(), StringComparison.Ordinal);
    Assert.Empty(driver.GeneratedSources());
  }

  [Fact]
  public void Nested_Target_Is_Error()
  {
    // 嵌套目标此前会生成命名空间级的「幽灵类型」：零编译错误，用户类型却拿不到任何成员
    var body = """
      namespace Probe
      {
        public partial class Outer
        {
          [SbBitConverterArray(typeof(int), 4)]
          public partial struct Nested { }
        }
      }
      """;

    var driver = GeneratorTestHost.RunOnce(Header + body);
    var hit = Assert.Single(driver.GeneratorDiagnostics(), static d => d.Id == "SBBIT0010");

    Assert.Equal(DiagnosticSeverity.Error, hit.Severity);
    Assert.Empty(driver.GeneratedSources());
  }

  // ── SBBIT0011：同一类型同时标注两个容器特性 ──

  [Fact]
  public void Both_Container_Attributes_Is_Error()
  {
    var body = """
      namespace Probe
      {
        [SbBitConverterArray(typeof(int), 4)]
        [SbBitConverterStruct]
        public partial struct Both { }
      }
      """;

    var driver = GeneratorTestHost.RunOnce(Header + body);
    var hit = Assert.Single(driver.GeneratorDiagnostics(), static d => d.Id == "SBBIT0011");

    Assert.Equal(DiagnosticSeverity.Error, hit.Severity);
    Assert.Empty(driver.GeneratedSources());
  }

  // ── SBBIT0012：自带 StructLayout 缺少正的 Size ──

  [Fact]
  public void User_StructLayout_Without_Size_Is_Error()
  {
    var body = """
      namespace Probe
      {
        [StructLayout(LayoutKind.Explicit)]
        [SbBitConverterArray(typeof(int), 4)]
        public partial struct Broken { }
      }
      """;

    var driver = GeneratorTestHost.RunOnce(Header + body);
    var hit = Assert.Single(driver.GeneratorDiagnostics(), static d => d.Id == "SBBIT0012");

    Assert.Equal(DiagnosticSeverity.Error, hit.Severity);
    Assert.Contains("16", hit.GetMessage(), StringComparison.Ordinal); // 期望的总尺寸 4 × 4
    Assert.Empty(driver.GeneratedSources());
  }

  [Fact]
  public void User_StructLayout_With_Size_Does_Not_Warn()
  {
    // 仓库自身的 Int4WithLayout 就是这一形态（Size = 16）
    var body = """
      namespace Probe
      {
        [StructLayout(LayoutKind.Explicit, Size = 16)]
        [SbBitConverterArray(typeof(int), 4)]
        public partial struct Fine { }
      }
      """;

    Assert.DoesNotContain(DiagnosticsOf(body), static d => d.Id == "SBBIT0012");
  }

  // SBBIT0001 的字段侧覆盖。

  [Fact]
  public void Char_And_Bool_Fields_Also_Warn()
  {
    var body = """
      namespace Probe
      {
        [SbBitConverterStruct]
        [StructLayout(LayoutKind.Explicit)]
        public partial struct WithTrapFields
        {
          [FieldOffset(0)] public char C;
          [FieldOffset(2)] public bool Flag;
          [FieldOffset(4)] public int I;
        }
      }
      """;

    var hits = DiagnosticsOf(body).Where(static d => d.Id == "SBBIT0001").ToArray();

    Assert.Equal(2, hits.Length);
    Assert.All(hits, static d => Assert.Equal(DiagnosticSeverity.Info, d.Severity));
  }

  // SBBIT0016：未标注容器的多字段复合类型按整块变换

  [Fact]
  public void Unattributed_Composite_Element_Warns_0016()
  {
    var body = $$"""
      namespace Probe
      {
        {{CustomStruct}}

        [SbBitConverterArray(typeof(CustomElem), 2, ElementSize = 8)]
        public partial struct Arr { }
      }
      """;

    var hit = Assert.Single(DiagnosticsOf(body), static d => d.Id == "SBBIT0016");
    Assert.Equal(DiagnosticSeverity.Warning, hit.Severity);
    Assert.Contains("CustomElem", hit.GetMessage(), StringComparison.Ordinal);
  }

  [Fact]
  public void Attributed_Composite_Element_Does_Not_Warn_0016()
  {
    var body = """
      namespace Probe
      {
        [SbBitConverterStruct]
        [StructLayout(LayoutKind.Explicit, Size = 4)]
        public partial struct Inner
        {
          [FieldOffset(0)] public int A;
        }

        [SbBitConverterArray(typeof(Inner), 2, ElementSize = 4)]
        public partial struct Arr { }
      }
      """;

    Assert.DoesNotContain(DiagnosticsOf(body), static d => d.Id == "SBBIT0016");
  }

  [Fact]
  public void Single_Field_Plain_Struct_Does_Not_Warn_0016()
  {
    // 单字段包装整块变换与逐字段等价，不是缺陷。
    var body = """
      namespace Probe
      {
        public struct Wrapper { public int A; }

        [SbBitConverterArray(typeof(Wrapper), 2, ElementSize = 4)]
        public partial struct Arr { }

        [SbBitConverterStruct]
        [StructLayout(LayoutKind.Explicit, Size = 4)]
        public partial struct Holder
        {
          [FieldOffset(0)] public Wrapper Value;
        }
      }
      """;

    Assert.DoesNotContain(DiagnosticsOf(body), static d => d.Id == "SBBIT0016");
  }

  [Fact]
  public void Unattributed_Composite_Field_Warns_0016_Per_Field()
  {
    var body = $$"""
      namespace Probe
      {
        {{CustomStruct}}

        [SbBitConverterStruct]
        [StructLayout(LayoutKind.Explicit, Size = 8)]
        public partial struct Holder
        {
          [FieldOffset(0)] public CustomElem Value;
        }
      }
      """;

    var hit = Assert.Single(DiagnosticsOf(body), static d => d.Id == "SBBIT0016");
    Assert.Equal(DiagnosticSeverity.Warning, hit.Severity);
    Assert.Contains("CustomElem", hit.GetMessage(), StringComparison.Ordinal);
  }

  [Fact]
  public void Constructor_Sourced_Composite_Does_Not_Warn_0016()
  {
    // 提供了序列化构造器与实例 WriteTo 的类型走构造器逐字段读取，不是整块变换。
    var body = """
      namespace Probe
      {
        public struct HandWritten
        {
          public int A;
          public int B;

          public HandWritten(ReadOnlySpan<byte> data, BigAndSmallEndianEncodingMode mode)
          {
            A = data.Slice(0, 4).ToT<int>(mode);
            B = data.Slice(4, 4).ToT<int>(mode);
          }

          public void WriteTo(Span<byte> span, BigAndSmallEndianEncodingMode mode)
          {
            A.WriteTo<int>(span.Slice(0, 4), mode);
            B.WriteTo<int>(span.Slice(4, 4), mode);
          }
        }

        [SbBitConverterArray(typeof(HandWritten), 2, ElementSize = 8)]
        public partial struct Arr { }
      }
      """;

    Assert.DoesNotContain(DiagnosticsOf(body), static d => d.Id == "SBBIT0016");
  }
}
