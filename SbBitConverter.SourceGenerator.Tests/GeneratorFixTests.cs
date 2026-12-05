using SbBitConverter.SourceGenerator.Tests.Infrastructure;
using Microsoft.CodeAnalysis;
using Xunit;

namespace SbBitConverter.SourceGenerator.Tests;

/// <summary>各输入形态到产物与诊断的转换测试。</summary>
/// <remarks>每条测试同时检查诊断符合预期与「用户代码 + 生成代码」零编译错误；后者能发现诊断通过但产物不可编译的问题。</remarks>
public class GeneratorFixTests
{
  private const string Header =
    "using System;\nusing System.Runtime.InteropServices;\nusing Sb.Extensions.System;\nusing SbBitConverter.Attributes;\n";

  internal static Diagnostic[] DiagnosticsOf(string body)
    => [.. GeneratorTestHost.RunOnce(Header + body).GeneratorDiagnostics()];

  internal static string TextOf(string body)
    => string.Join("\n", GeneratorTestHost.RunOnce(Header + body).GeneratedSources().Values);

  internal static void AssertCompiles(string body)
  {
    var errors = GeneratorTestHost.CompileWithGenerated(Header + body).Errors();
    Assert.True(errors.Length == 0,
      "生成代码存在编译错误：" + string.Join("\n", errors.Select(static e => e.ToString())));
  }

  // readonly

  [Fact]
  public void Readonly_Struct_Omits_ReadFromBytes()
  {
    const string body = """
      namespace Probe
      {
        [SbBitConverterStruct]
        [StructLayout(LayoutKind.Explicit, Size = 4)]
        public readonly partial struct Frame
        {
          [FieldOffset(0)] public readonly int A;
        }
      }
      """;

    var driver = GeneratorTestHost.RunOnce(Header + body);
    Assert.Empty(driver.GeneratorDiagnostics().Where(static d => d.Severity == DiagnosticSeverity.Error));

    var text = string.Join("\n", driver.GeneratedSources().Values);
    Assert.DoesNotContain("public void ReadFromBytes(", text, StringComparison.Ordinal);
    AssertCompiles(body);
  }

  [Fact]
  public void Readonly_Field_Is_Not_Written_By_ReadFromBytes()
  {
    const string body = """
      namespace Probe
      {
        [SbBitConverterStruct]
        [StructLayout(LayoutKind.Explicit, Size = 8)]
        public partial struct Frame
        {
          [FieldOffset(0)] public int Ok;
          [FieldOffset(4)] public readonly int Ro;
        }
      }
      """;

    var text = TextOf(body);
    var readIndex = text.IndexOf("public void ReadFromBytes(", StringComparison.Ordinal);
    Assert.True(readIndex >= 0, "未生成 ReadFromBytes");
    Assert.DoesNotContain("this.Ro", text[readIndex..], StringComparison.Ordinal);

    AssertCompiles(body);
  }

  // StructLayout 契约

  [Fact]
  public void Sequential_Layout_Is_Error_And_Generates_Nothing()
  {
    const string body = """
      namespace Probe
      {
        [StructLayout(LayoutKind.Sequential, Size = 16)]
        [SbBitConverterArray(typeof(int), 4)]
        public partial struct Bad { }
      }
      """;

    var driver = GeneratorTestHost.RunOnce(Header + body);
    var hit = Assert.Single(driver.GeneratorDiagnostics(), static d => d.Id == "SBBIT0012");
    Assert.Equal(DiagnosticSeverity.Error, hit.Severity);
    Assert.Empty(driver.GeneratedSources());
  }

  [Theory]
  [InlineData(4)]
  [InlineData(64)]
  public void Declared_Size_Mismatch_Is_Error(int declaredSize)
  {
    var body = $$"""
      namespace Probe
      {
        [StructLayout(LayoutKind.Explicit, Size = {{declaredSize}})]
        [SbBitConverterArray(typeof(int), 4)]
        public partial struct Bad { }
      }
      """;

    var driver = GeneratorTestHost.RunOnce(Header + body);
    var hit = Assert.Single(driver.GeneratorDiagnostics(), static d => d.Id == "SBBIT0012");
    Assert.Equal(DiagnosticSeverity.Error, hit.Severity);
    Assert.Contains("16", hit.GetMessage(), StringComparison.Ordinal); // 期望尺寸固定为 4×4
    Assert.Empty(driver.GeneratedSources());
  }

  [Fact]
  public void Overflow_Is_009_After_Placeholder_Resolution()
  {
    // 自定义元素 + 显式 ElementSize 绕开 006/007，直接命中 long 溢出检查（占位值 -1 会被 elementSize > 0 短路）。
    const string body = """
      namespace Probe
      {
        public struct Elem { public int A; public int B; }

        [SbBitConverterArray(typeof(Elem), 536870912, ElementSize = 8)]
        public partial struct Bad { }
      }
      """;

    var driver = GeneratorTestHost.RunOnce(Header + body);
    var hit = Assert.Single(driver.GeneratorDiagnostics(), static d => d.Id == "SBBIT0009");
    Assert.Equal(DiagnosticSeverity.Error, hit.Severity);
    Assert.Contains("536870912", hit.GetMessage(), StringComparison.Ordinal);
    Assert.Empty(driver.GeneratedSources());
  }

  // record struct

  [Fact]
  public void Record_Struct_Array_Is_Generated()
  {
    const string body = """
      namespace Probe
      {
        [SbBitConverterArray(typeof(int), 4)]
        public partial record struct R { }
      }
      """;

    var driver = GeneratorTestHost.RunOnce(Header + body);
    Assert.Single(driver.GeneratedSources());
    Assert.Contains("partial record struct R", string.Join("\n", driver.GeneratedSources().Values),
      StringComparison.Ordinal);
    AssertCompiles(body);
  }

  [Fact]
  public void Record_Struct_Struct_Is_Generated()
  {
    const string body = """
      namespace Probe
      {
        [SbBitConverterStruct]
        [StructLayout(LayoutKind.Explicit, Size = 4)]
        public partial record struct R
        {
          [FieldOffset(0)] public int A;
        }
      }
      """;

    var driver = GeneratorTestHost.RunOnce(Header + body);
    Assert.Single(driver.GeneratedSources());
    AssertCompiles(body);
  }

  // readonly + decimal

  [Fact]
  public void Readonly_Decimal_Array_Compiles()
  {
    // readonly 容器走与可变容器相同的写路径，不调用不存在的 new decimal(span, mode)。
    const string body = """
      namespace Probe
      {
        [SbBitConverterArray(typeof(decimal), 2)]
        public readonly partial struct Dec { }
      }
      """;

    var text = TextOf(body);
    Assert.DoesNotContain("new decimal(", text, StringComparison.Ordinal);
    AssertCompiles(body);
  }

  // 尺寸三态 / 非 unmanaged

  [Fact]
  public void Nullable_Field_Is_Skipped_With_002_And_Compiles()
  {
    const string body = """
      namespace Probe
      {
        [SbBitConverterStruct]
        [StructLayout(LayoutKind.Explicit, Size = 12)]
        public partial struct S
        {
          [FieldOffset(0)] public int? N;
          [FieldOffset(8)] public int Ok;
        }
      }
      """;

    var driver = GeneratorTestHost.RunOnce(Header + body);
    Assert.Contains(driver.GeneratorDiagnostics(), static d => d.Id == "SBBIT0002");
    var text = string.Join("\n", driver.GeneratedSources().Values);
    Assert.Contains("this.Ok", text, StringComparison.Ordinal);
    Assert.DoesNotContain("this.N", text, StringComparison.Ordinal);
    AssertCompiles(body);
  }

  [Fact]
  public void Managed_Struct_Field_Is_Skipped_With_002()
  {
    const string body = """
      namespace Probe
      {
        public struct Managed { public string S; }

        [SbBitConverterStruct]
        [StructLayout(LayoutKind.Explicit, Size = 8)]
        public partial struct S
        {
          [FieldOffset(0)] public Managed Bad;
        }
      }
      """;

    var driver = GeneratorTestHost.RunOnce(Header + body);
    Assert.Contains(driver.GeneratorDiagnostics(), static d => d.Id == "SBBIT0002");
    AssertCompiles(body);
  }

  [Fact]
  public void Nullable_Element_Type_Is_008()
  {
    const string body = """
      namespace Probe
      {
        [SbBitConverterArray(typeof(int?), 4)]
        public partial struct Bad { }
      }
      """;

    var driver = GeneratorTestHost.RunOnce(Header + body);
    var hit = Assert.Single(driver.GeneratorDiagnostics(), static d => d.Id == "SBBIT0008");
    Assert.Equal(DiagnosticSeverity.Error, hit.Severity);
    Assert.Empty(driver.GeneratedSources());
  }

  // 属性字段

  [Fact]
  public void CustomStruct_Property_Field_Compiles()
  {
    const string body = """
      namespace Probe
      {
        [SbBitConverterStruct]
        [StructLayout(LayoutKind.Explicit, Size = 4)]
        public partial struct Inner
        {
          [FieldOffset(0)] public int A;
        }

        [SbBitConverterStruct]
        [StructLayout(LayoutKind.Explicit, Size = 4)]
        public partial struct P
        {
          [field: FieldOffset(0)] public Inner Value { get; set; }
        }
      }
      """;

    var driver = GeneratorTestHost.RunOnce(Header + body);
    Assert.Empty(driver.GeneratorDiagnostics().Where(static d => d.Severity == DiagnosticSeverity.Error));

    var text = string.Join("\n", driver.GeneratedSources().Values);
    Assert.Contains("this.Value =", text, StringComparison.Ordinal);
    AssertCompiles(body);
  }

  [Fact]
  public void InitOnly_Property_Field_Compiles()
  {
    const string body = """
      namespace Probe
      {
        [SbBitConverterStruct]
        [StructLayout(LayoutKind.Explicit, Size = 8)]
        public partial struct S
        {
          [field: FieldOffset(0)] public int Value { get; init; }
          [FieldOffset(4)] public int Other;
        }
      }
      """;

    AssertCompiles(body);
  }

  [Fact]
  public void GetOnly_Property_Is_Reported_As_002_And_Compiles()
  {
    const string body = """
      namespace Probe
      {
        [SbBitConverterStruct]
        [StructLayout(LayoutKind.Explicit, Size = 4)]
        public partial struct S
        {
          [field: FieldOffset(0)] public int Value { get; }
        }
      }
      """;

    var driver = GeneratorTestHost.RunOnce(Header + body);
    Assert.Contains(driver.GeneratorDiagnostics(), static d => d.Id == "SBBIT0002");
    AssertCompiles(body);
  }

  // 关键字标识符

  [Fact]
  public void Keyword_Type_And_Namespace_Compile()
  {
    const string body = """
      namespace @class
      {
        [SbBitConverterArray(typeof(int), 4)]
        public partial struct @int { }
      }
      """;

    var driver = GeneratorTestHost.RunOnce(Header + body);
    var text = string.Join("\n", driver.GeneratedSources().Values);
    Assert.Contains("namespace @class", text, StringComparison.Ordinal);
    Assert.Contains("partial struct @int", text, StringComparison.Ordinal);
    AssertCompiles(body);
  }

  [Fact]
  public void Keyword_Field_Names_Compile()
  {
    const string body = """
      namespace Probe
      {
        [SbBitConverterStruct]
        [StructLayout(LayoutKind.Explicit, Size = 8)]
        public partial struct Kw
        {
          [FieldOffset(0)] public int @class;
          [FieldOffset(4)] public int @event;
        }
      }
      """;

    var text = TextOf(body);
    Assert.Contains("this.@class", text, StringComparison.Ordinal);
    AssertCompiles(body);
  }

  // 指针宽度

  [Fact]
  public void Nint_Struct_Field_Uses_Runtime_Size_Expression()
  {
    const string body = """
      namespace Probe
      {
        [SbBitConverterStruct]
        [StructLayout(LayoutKind.Explicit, Size = 8)]
        public partial struct Ptr
        {
          [FieldOffset(0)] public nint Handle;
        }
      }
      """;

    var driver = GeneratorTestHost.RunOnce(Header + body);
    var text = string.Join("\n", driver.GeneratedSources().Values);

    Assert.Contains("data.Slice(0, Unsafe.SizeOf<", text, StringComparison.Ordinal);
    Assert.DoesNotContain("data.Slice(0, 8)", text, StringComparison.Ordinal);
    Assert.Contains(driver.GeneratorDiagnostics(),
      static d => d.Id == "SBBIT0015" && d.Severity == DiagnosticSeverity.Info);
    AssertCompiles(body);
  }

  [Fact]
  public void Pointer_Array_Without_ElementSize_Is_006()
  {
    const string body = """
      namespace Probe
      {
        [SbBitConverterArray(typeof(nint), 4)]
        public partial struct Bad { }
      }
      """;

    var driver = GeneratorTestHost.RunOnce(Header + body);
    var hit = Assert.Single(driver.GeneratorDiagnostics(), static d => d.Id == "SBBIT0006");
    Assert.Equal(DiagnosticSeverity.Error, hit.Severity);
    Assert.Empty(driver.GeneratedSources());
  }

  [Fact]
  public void Pointer_Array_With_ElementSize_Generates_And_Warns_015()
  {
    const string body = """
      namespace Probe
      {
        [SbBitConverterArray(typeof(nint), 4, ElementSize = 8)]
        public partial struct Ptr4 { }
      }
      """;

    var driver = GeneratorTestHost.RunOnce(Header + body);
    Assert.Single(driver.GeneratedSources());
    Assert.Contains(driver.GeneratorDiagnostics(),
      static d => d.Id == "SBBIT0015" && d.Severity == DiagnosticSeverity.Info);
    AssertCompiles(body);
  }

  // Slice 语义

  [Fact]
  public void Slice_Delegates_To_Span_Semantics()
  {
    const string body = """
      namespace Probe
      {
        [SbBitConverterArray(typeof(int), 4)]
        public partial struct S { }
      }
      """;

    var text = TextOf(body);
    Assert.Contains("return AsSpan().Slice(start, length);", text, StringComparison.Ordinal);
  }

  // HintName 单射

  [Fact]
  public void HintName_Is_Injective()
  {
    const string body = """
      namespace A
      {
        [SbBitConverterArray(typeof(int), 4)]
        public partial struct B_C { }
      }

      namespace A_B
      {
        [SbBitConverterArray(typeof(int), 4)]
        public partial struct C { }
      }
      """;

    var generated = GeneratorTestHost.RunOnce(Header + body).GeneratedSources();
    Assert.Equal(2, generated.Count);
    var keys = generated.Keys.ToArray();
    Assert.True(keys.Any(static k => k.Contains("A__B-C", StringComparison.Ordinal)),
      "实际 hint：" + string.Join(", ", keys));
    Assert.True(keys.Any(static k => k.Contains("A-B__C", StringComparison.Ordinal)),
      "实际 hint：" + string.Join(", ", keys));
  }

  [Fact]
  public void HintName_For_Plain_Names_Is_Unchanged()
  {
    const string body = """
      namespace Probe
      {
        [SbBitConverterArray(typeof(int), 4)]
        public partial struct Int4 { }
      }
      """;

    var generated = GeneratorTestHost.RunOnce(Header + body).GeneratedSources();
    Assert.True(generated.ContainsKey("Probe_Int4_SbBitConverterArray.g.cs"),
      "实际 hint：" + string.Join(", ", generated.Keys));
  }
}
