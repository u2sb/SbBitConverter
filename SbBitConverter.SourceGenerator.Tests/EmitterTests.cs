using System.Collections.Immutable;
using SbBitConverter.SourceGenerator.Emitting;
using SbBitConverter.SourceGenerator.Modeling;
using Xunit;

namespace SbBitConverter.SourceGenerator.Tests;

/// <summary>直接构造模型校验发射器输出，无需启动编译器。</summary>
/// <remarks>覆盖 <c>Models.cs</c> / <c>DataSheetFrame.cs</c> 未触及的边界：全局命名空间、<c>IntPtr</c> 占位值解析、<c>pack</c> 全谱、未知尺寸字段；逐字节一致性由 <see cref="BaselineSnapshotTests" /> 负责。</remarks>
public class EmitterTests
{
  // ── 测试数据构造 ──

  private static ArrayModel ArrayOf(
    string structName = "Int4",
    string namespaceName = "N",
    bool isGlobalNamespace = false,
    string elementTypeName = "int",
    int elementSize = 4,
    int length = 4,
    int mode = 0,
    bool hasStructLayoutAttribute = false,
    bool isReadonlyStruct = false,
    bool isBaseType = true,
    bool generateExtendedApi = false)
    => new(
      HintName: (isGlobalNamespace ? string.Empty : namespaceName + "_") + structName + "_SbBitConverterArray.g.cs",
      StructName: structName,
      NamespaceName: namespaceName,
      IsGlobalNamespace: isGlobalNamespace,
      ElementTypeName: elementTypeName,
      ElementSize: elementSize,
      Length: length,
      Mode: mode,
      HasStructLayoutAttribute: hasStructLayoutAttribute,
      IsReadonlyStruct: isReadonlyStruct,
      IsBaseType: isBaseType,
      GenerateExtendedApi: generateExtendedApi);

  private static StructModel Struct(
    string structName = "MyStruct",
    string namespaceName = "N",
    bool isGlobalNamespace = false,
    int encodingMode = 0,
    bool generateExtendedApi = false,
    params FieldModel[] fields)
    => new(
      HintName: (isGlobalNamespace ? string.Empty : namespaceName + "_") + structName + "_SbBitConverterStruct.g.cs",
      StructName: structName,
      NamespaceName: namespaceName,
      IsGlobalNamespace: isGlobalNamespace,
      EncodingMode: encodingMode,
      Fields: new EquatableArray<FieldModel>([.. fields]),
      GenerateExtendedApi: generateExtendedApi);

  private static string[] Lines(string text) => text.Replace("\r\n", "\n").Split('\n');

  // SizeResolver

  [Fact]
  public void SizeResolver_Replaces_Placeholder() => Assert.Equal(8, SizeResolver.Resolve(ModelConstants.PointerSizePlaceholder, 8));

  [Theory]
  [InlineData(0, 4, 0)]
  [InlineData(1, 4, 1)]
  [InlineData(16, 4, 16)]
  [InlineData(int.MinValue, 4, int.MinValue)]
  public void SizeResolver_Keeps_Other_Values(int size, int pointerSize, int expected)
    => Assert.Equal(expected, SizeResolver.Resolve(size, pointerSize));

  // EquatableArray

  [Fact]
  public void EquatableArray_Has_Sequence_Equality()
  {
    var a = new EquatableArray<FieldModel>([new FieldModel("X", "int", 0, 4)]);
    var b = new EquatableArray<FieldModel>([new FieldModel("X", "int", 0, 4)]);
    var c = new EquatableArray<FieldModel>([new FieldModel("Y", "int", 0, 4)]);

    Assert.True(a == b);
    Assert.False(a == c);
    Assert.Equal(a.GetHashCode(), b.GetHashCode());
  }

  [Fact]
  public void EquatableArray_Default_And_Empty_Are_Equal()
  {
    Assert.Empty(default(EquatableArray<FieldModel>));
    Assert.True(default(EquatableArray<FieldModel>) == EquatableArray<FieldModel>.Empty);
  }

  // ArrayEmitter

  [Fact]
  public void ArrayEmitter_Global_Namespace_Omits_Wrapper()
  {
    var text = ArrayEmitter.Emit(ArrayOf(isGlobalNamespace: true, namespaceName: string.Empty), 8);
    var lines = Lines(text);

    Assert.DoesNotContain(lines, static l => l.StartsWith("namespace ", StringComparison.Ordinal));
    Assert.Contains("partial struct Int4", lines);

    // 大括号配对：无命名空间包裹时只有 struct 本体那一对
    Assert.Equal(1, lines.Count(static l => l == "{"));
  }

  [Fact]
  public void ArrayEmitter_Namespaced_Wraps_In_Namespace_Block()
  {
    var lines = Lines(ArrayEmitter.Emit(ArrayOf(), 8));

    Assert.Contains("namespace N", lines);
    Assert.Equal(2, lines.Count(static l => l == "{"));
  }

  [Fact]
  public void ArrayEmitter_Readonly_Struct_Uses_ReadOnly_Span_And_Emits_Error_Stub_For_ReadFromBytes()
  {
    var text = ArrayEmitter.Emit(ArrayOf(isReadonlyStruct: true), 8);

    Assert.Contains("public ReadOnlySpan<int> AsSpan()", text);
    Assert.Contains("CreateReadOnlySpan(in _item0, 4)", text);
    Assert.Contains("private readonly int _item0;", text);
    // readonly 容器没有可写路径：ReadFromBytes 发射为报错占位，拦截会整块变换的泛型扩展（CS0619）。
    Assert.Contains(
      "public void ReadFromBytes(ReadOnlySpan<byte> data, Sb.Extensions.System.BigAndSmallEndianEncodingMode mode = (Sb.Extensions.System.BigAndSmallEndianEncodingMode)0) => throw new NotSupportedException();",
      text, StringComparison.Ordinal);
    Assert.Contains("[Obsolete(", text);
  }

  [Fact]
  public void ArrayEmitter_Mutable_Struct_Emits_ReadFromBytes_And_Ref_Indexer()
  {
    var text = ArrayEmitter.Emit(ArrayOf(), 8);

    Assert.Contains("public void ReadFromBytes(ReadOnlySpan<byte> data,", text);
    Assert.Contains("public ref int this[int index]", text);
    Assert.Contains("CreateSpan(ref _item0, 4)", text);
  }

  [Fact]
  public void ArrayEmitter_Existing_StructLayout_Suppresses_Generated_Attribute()
  {
    Assert.DoesNotContain("[StructLayout(", ArrayEmitter.Emit(ArrayOf(hasStructLayoutAttribute: true), 8));
    Assert.Contains("[StructLayout(", ArrayEmitter.Emit(ArrayOf(hasStructLayoutAttribute: false), 8));
  }

  [Theory]
  [InlineData(1, 1)]
  [InlineData(2, 2)]
  [InlineData(3, 1)] // 奇数尺寸无匹配，pack 退回 1
  [InlineData(4, 4)]
  [InlineData(6, 2)]
  [InlineData(8, 8)]
  [InlineData(12, 4)]
  [InlineData(16, 16)]
  [InlineData(32, 32)]
  [InlineData(64, 64)]
  [InlineData(128, 128)]
  public void ArrayEmitter_Pack_Follows_ElementSize(int elementSize, int expectedPack)
  {
    var text = ArrayEmitter.Emit(ArrayOf(elementSize: elementSize, elementTypeName: "byte", length: 3), 8);

    Assert.Contains($"[StructLayout(LayoutKind.Explicit, Pack = {expectedPack}, Size = {elementSize * 3})]", text);
  }

  [Fact]
  public void ArrayEmitter_Resolves_IntPtr_Element_Size()
  {
    // 建模期留下占位值，发射期按平台解析
    var model = ArrayOf(elementTypeName: "nint", elementSize: ModelConstants.PointerSizePlaceholder, length: 2);

    var on64 = ArrayEmitter.Emit(model, 8);
    var on32 = ArrayEmitter.Emit(model, 4);

    Assert.Contains("[StructLayout(LayoutKind.Explicit, Pack = 8, Size = 16)]", on64);
    Assert.Contains("[StructLayout(LayoutKind.Explicit, Pack = 4, Size = 8)]", on32);
    // 占位值须同时驱动 StructLayout 尺寸与 bulk 调用的 elementSize 参数
    Assert.Contains("ReadBulk(data, CreateSpan(ref _item0, 2), 8, mode);", on64);
    Assert.Contains("ReadBulk(data, CreateSpan(ref _item0, 2), 4, mode);", on32);
  }

  [Fact]
  public void ArrayEmitter_Custom_Element_Type_Uses_ReadFromBytes_Branch()
  {
    var text = ArrayEmitter.Emit(
      ArrayOf(elementTypeName: "MyStruct", elementSize: 8, isBaseType: false), 8);

    Assert.Contains("items[i] = default; items[i].ReadFromBytes(data.Slice(i * 8, 8), mode);", text);
    Assert.DoesNotContain("ToT<MyStruct>", text);
  }

  // 单锚点字段 + 循环

  [Fact]
  public void ArrayEmitter_Emits_Exactly_One_Anchor_Field()
  {
    var text = ArrayEmitter.Emit(ArrayOf(length: 8), 8);

    // 只有一个 _item0 作锚点，总尺寸由 StructLayout(Size=…) 给定。
    Assert.Equal(1, Lines(text).Count(static l => l.Contains("[FieldOffset(", StringComparison.Ordinal)));
    Assert.Contains("  [FieldOffset(0)]private int _item0;", text);
    Assert.DoesNotContain("_item1", text);
  }

  /// <summary>发射器代码与产物规模都是 O(1)，与 <c>Length</c> 无关。</summary>
  [Theory]
  [InlineData(1)]
  [InlineData(4)]
  [InlineData(256)]
  [InlineData(10000)]
  public void ArrayEmitter_Output_Size_Is_Independent_Of_Length(int length)
  {
    var small = Lines(ArrayEmitter.Emit(ArrayOf(length: 4), 8));
    var other = Lines(ArrayEmitter.Emit(ArrayOf(length: length), 8));

    Assert.Equal(small.Length, other.Length);
  }

  [Fact]
  public void ArrayEmitter_Readonly_Constructor_Uses_UnsafeAsRef_For_Writable_Span()
  {
    var text = ArrayEmitter.Emit(ArrayOf(isReadonlyStruct: true, length: 4), 8);

    // readonly 字段在构造函数里仍需可写 Span 才能交给 bulk 读入
    Assert.Contains("ReadBulk(data, CreateSpan(ref Unsafe.AsRef(in _item0), 4), 4, mode);", text);
  }

  [Fact]
  public void ArrayEmitter_Mutable_Constructor_Uses_Direct_Field_Anchor()
  {
    var text = ArrayEmitter.Emit(ArrayOf(isReadonlyStruct: false, length: 4), 8);

    Assert.Contains("ReadBulk(data, CreateSpan(ref _item0, 4), 4, mode);", text);
    Assert.DoesNotContain("Unsafe.AsRef", text);
  }

  // 基元类型走整体路径，非基元类型逐元素。

  [Fact]
  public void ArrayEmitter_BaseType_Uses_Bulk_Paths_And_No_PerElement_Loop()
  {
    var text = ArrayEmitter.Emit(ArrayOf(elementTypeName: "int", elementSize: 4, length: 256), 8);

    Assert.Contains("ReadBulk(data, CreateSpan(ref _item0, 256), 4, mode);", text);
    // WriteBulk 必须带显式类型实参：C# 12 无法从 Span<T> 推断 ReadOnlySpan<T>。
    Assert.Contains("WriteBulk<int>(AsSpan(), span, 4, mode);", text);
    Assert.Contains("ReadBulk(data, AsSpan(), 4, mode);", text);
    // 整体路径下不应再有元素循环，也不应出现逐元素 ToT
    Assert.DoesNotContain("for (var i = 0;", text);
    Assert.DoesNotContain("ToT<", text);
  }

  [Fact]
  public void ArrayEmitter_NonBaseType_Uses_PerElement_Loop_And_No_Bulk()
  {
    var text = ArrayEmitter.Emit(
      ArrayOf(elementTypeName: "MyStruct", elementSize: 8, isBaseType: false, length: 3), 8);

    Assert.Contains("for (var i = 0; i < 3; i++)", text);
    Assert.Contains("items[i].ReadFromBytes(data.Slice(i * 8, 8), mode);", text);

    // 非基元元素的写站点不能带显式类型实参：带上会让重载解析落到运行库的整块翻转泛型扩展，
    // 与逐字段读路径不对称，ABCD/BADC 下静默错字节。
    Assert.Contains("items[i].WriteTo(span.Slice(i * 8, 8), mode);", text);
    Assert.DoesNotContain("items[i].WriteTo<", text);

    Assert.DoesNotContain("ReadBulk", text);
    Assert.DoesNotContain("WriteBulk", text);
  }

  /// <summary>非基元产物中任何写站点都不出现显式类型实参，覆盖主 <c>WriteTo</c> 循环与 <c>View</c> 的写站点。</summary>
  /// <remarks>只检查代码行：生成文件的 XML 文档注释也含 <c>&lt;c&gt;WriteTo&lt;/c&gt;</c>，朴素子串匹配会误命中。</remarks>
  [Fact]
  public void T3_Product_Has_No_Explicit_Type_Arguments_On_Write()
  {
    var text = ArrayEmitter.Emit(
      ArrayOf(elementTypeName: "MyStruct", elementSize: 8, isBaseType: false, length: 3, generateExtendedApi: true),
      8);

    var codeLines = text
      .Split('\n')
      .Where(static line => !line.TrimStart().StartsWith("///", StringComparison.Ordinal));

    var code = string.Join("\n", codeLines);
    Assert.DoesNotContain("WriteTo<", code, StringComparison.Ordinal);
  }

  [Fact]
  public void ArrayEmitter_Emits_Count_Length_And_Pragma_List()
  {
    var text = ArrayEmitter.Emit(ArrayOf(length: 7), 8);

    Assert.Contains("public int Length => 7;", text);
    Assert.Contains("public int Count => 7;", text);
    Assert.Contains("#pragma warning disable CS1591", text);
    Assert.Contains("#pragma warning restore CS1591", text);
    Assert.DoesNotContain("#pragma warning disable\n", text);
  }

  // StructEmitter

  [Fact]
  public void StructEmitter_Emits_Statements_By_Field_Size()
  {
    var text = StructEmitter.Emit(
      Struct(fields:
      [
        new FieldModel("A", "int", 0, 4),
        new FieldModel("B", "MyStruct", 4, 0),
        new FieldModel("C", "short", 8, 2)
      ]),
      pointerSize: 8);

    Assert.Contains("this.A = data.Slice(0, 4).ToT<int>(mode);", text);
    Assert.Contains("this.B = default; this.B.ReadFromBytes(data.Slice(4, Unsafe.SizeOf<MyStruct>()), mode);", text);
    Assert.Contains("this.C = data.Slice(8, 2).ToT<short>(mode);", text);
    Assert.Contains("this.A.WriteTo<int>(span.Slice(0, 4), mode);", text);
    Assert.Contains("this.B.WriteTo(span.Slice(4, Unsafe.SizeOf<MyStruct>()), mode);", text);
  }

  [Fact]
  public void StructEmitter_Unsupported_Field_Size_Emits_Empty_Line()
  {
    // 尺寸不在 {0,1,2,4,8} 时静默跳过，不报诊断。
    var text = StructEmitter.Emit(Struct(fields: [new FieldModel("A", "Weird", 0, 99)]), 8);

    Assert.DoesNotContain("this.A", text);
    Assert.Contains("public void ReadFromBytes(ReadOnlySpan<byte> data,", text);
  }

  [Fact]
  public void StructEmitter_Preserves_Extra_Blank_Line_After_Field_Statements()
  {
    // 子构建器已以换行结尾，直接追加会多出一个空行；该空行是产物快照的一部分，必须保持。
    var lines = Lines(StructEmitter.Emit(Struct(fields: [new FieldModel("A", "int", 0, 4)]), 8));

    var statement = Array.IndexOf(lines, "    this.A = data.Slice(0, 4).ToT<int>(mode);");
    Assert.True(statement >= 0, "未找到字段语句");
    Assert.Equal(string.Empty, lines[statement + 1]);
    Assert.Equal("  }", lines[statement + 2]);
  }

  [Fact]
  public void StructEmitter_Resolves_IntPtr_Field_Size()
  {
    // 指针宽度不烘焙进产物：结构体侧发射 Unsafe.SizeOf<nint>()，两种宿主位数输出相同。
    var model = Struct(fields: [new FieldModel("Handle", "nint", 0, ModelConstants.PointerSizePlaceholder)]);

    var on64 = StructEmitter.Emit(model, 8);
    var on32 = StructEmitter.Emit(model, 4);

    Assert.Contains("data.Slice(0, Unsafe.SizeOf<nint>()).ToT<nint>(mode)", on64);
    Assert.Equal(on64, on32);
  }

  [Fact]
  public void StructEmitter_Global_Namespace_Omits_Wrapper()
  {
    var lines = Lines(StructEmitter.Emit(
      Struct(isGlobalNamespace: true, namespaceName: string.Empty, fields: [new FieldModel("A", "int", 0, 4)]), 8));

    Assert.DoesNotContain(lines, static l => l.StartsWith("namespace ", StringComparison.Ordinal));
    Assert.Equal(1, lines.Count(static l => l == "{"));
  }

  [Fact]
  public void StructEmitter_ToByteArray_Has_AggressiveInlining_Like_ArrayEmitter()
  {
    // 两侧一致
    var lines = Lines(StructEmitter.Emit(Struct(fields: [new FieldModel("A", "int", 0, 4)]), 8));
    var index = Array.FindIndex(lines, static l => l.Contains("public byte[] ToByteArray"));

    Assert.True(index >= 1);
    Assert.Equal("  [MethodImpl(MethodImplOptions.AggressiveInlining)]", lines[index - 1]);
  }

  [Fact]
  public void StructEmitter_Uses_EncodingMode_In_Default_Parameters()
  {
    var text = StructEmitter.Emit(Struct(encodingMode: 2, fields: [new FieldModel("A", "int", 0, 4)]), 8);

    Assert.Contains(")2)", text); // (BigAndSmallEndianEncodingMode)2
  }
}
