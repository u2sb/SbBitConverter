using System.Collections.Generic;
using System.Text;
using SbBitConverter.SourceGenerator.Modeling;
using static SbBitConverter.SourceGenerator.ConstTable;

namespace SbBitConverter.SourceGenerator.Emitting;

/// <summary><c>[SbBitConverterStruct]</c> 的代码发射器：模型加指针宽度生成源码文本。</summary>
/// <remarks>
/// 字段全部以已知尺寸连续覆盖容器时，本机编码模式的读写走 <c>MemoryMarshal</c> 整块快路径；
/// <c>readonly struct</c> 不发射 <c>ReadFromBytes</c>（改为报错占位）；尺寸三态、写入目标与指针宽度统一经 <see cref="FieldAccess" /> 求值。
/// </remarks>
internal static class StructEmitter
{
  private const string NativeMode = "global::Sb.Extensions.System.SbBitConverter.NativeMode";

  private const string MemoryMarshal = "global::System.Runtime.InteropServices.MemoryMarshal";

  /// <summary>生成源码。</summary>
  /// <param name="model">建模结果。</param>
  /// <param name="pointerSize">目标平台指针宽度；指针宽度字段在生成代码中按运行期表达式求值，不使用该参数。</param>
  public static string Emit(StructModel model, int pointerSize)
  {
    _ = pointerSize;

    var structName = model.StructName;
    var isGlobalNamespace = model.IsGlobalNamespace;
    var namespaceName = model.NamespaceName;
    var encodingMode = model.EncodingMode;

    var ctorBuilder = new StringBuilder();
    var writeBuilder = new StringBuilder();
    var readBuilder = new StringBuilder();

    var index = 0;
    foreach (var field in model.Fields)
    {
      var ctorStatement = FieldAccess.ConstructorStatement(field, index);
      if (ctorStatement is not null)
      {
        ctorBuilder.AppendLine("    " + ctorStatement);
      }

      var writeStatement = FieldAccess.WriteStatement(field);
      if (writeStatement is not null)
      {
        writeBuilder.AppendLine("    " + writeStatement);
      }

      var readStatement = FieldAccess.ReadStatement(field, index);
      if (readStatement is not null)
      {
        readBuilder.AppendLine("    " + readStatement);
      }

      index++;
    }

    // 整块快路径的条件：参与该操作的字段全部编译期已知尺寸且连续覆盖 [0, 总长)。
    // 运行期再核对 Unsafe.SizeOf 与覆盖总长相等，用户自带 StructLayout 留了尾部填充时快路径被 JIT 消除。
    var hasCtorFastPath = FieldAccess.HasContiguousCoverage(
      model.Fields, static f => FieldAccess.IsEmittable(f) && f.CanWriteInConstructor, out var ctorBulkLength);
    var hasWriteFastPath = FieldAccess.HasContiguousCoverage(
      model.Fields, FieldAccess.IsEmittable, out var writeBulkLength);
    var hasReadFastPath = false;
    var readBulkLength = 0;
    if (!model.IsReadonlyStruct)
    {
      hasReadFastPath = FieldAccess.HasContiguousCoverage(
        model.Fields, static f => FieldAccess.IsEmittable(f) && f.CanWriteOnRead, out readBulkLength);
    }

    var sb = new StringBuilder();
    EmitPreamble.Write(sb, includeInteropServices: false);

    if (!isGlobalNamespace)
    {
      sb.AppendLine($"namespace {namespaceName}");
      sb.AppendLine("{");
    }

    sb.AppendLine(model.IsRecordStruct ? $"partial record struct {structName}" : $"partial struct {structName}");
    sb.AppendLine("{");

    sb.AppendLine(
      $"  public {structName}(ReadOnlySpan<byte> data, {BigAndSmallEndianEncodingModeEnum} mode = ({BigAndSmallEndianEncodingModeEnum}){encodingMode})");
    sb.AppendLine("  {");
    sb.AppendLine($"    CheckLength(data, Unsafe.SizeOf<{structName}>());");
    if (hasCtorFastPath)
    {
      // readonly struct 的 this 不可写，经 Unsafe.AsRef 取可写引用整块写入（与数组容器同一手法）。
      EmitFastPath(sb, structName, ctorBulkLength,
        model.IsReadonlyStruct
          ? $"data.CopyTo({MemoryMarshal}.AsBytes(CreateSpan(ref Unsafe.AsRef(in this), 1)));"
          : $"this = {MemoryMarshal}.Read<{structName}>(data);");
    }

    // 子构建器自身已以换行结尾，故此处会多出一个空行 —— 保持既有产物形态（快照逐字节一致）。
    sb.AppendLine(ctorBuilder.ToString());
    sb.AppendLine("  }");
    sb.AppendLine();

    // 与 array 发射器一致：同样标记 AggressiveInlining。
    sb.AppendLine("  [MethodImpl(MethodImplOptions.AggressiveInlining)]");
    sb.AppendLine(
      $"  public byte[] ToByteArray({BigAndSmallEndianEncodingModeEnum} mode = ({BigAndSmallEndianEncodingModeEnum}){encodingMode})");
    sb.AppendLine("  {");
    sb.AppendLine($"    var data = new byte[Unsafe.SizeOf<{structName}>()];");
    sb.AppendLine("    WriteTo(data, mode);");
    sb.AppendLine("    return data;");
    sb.AppendLine("  }");
    sb.AppendLine();

    // 拦截单值扩展的 bool 重载：容器按元素编码，落到该重载会把整个容器当作单个值整块变换。
    sb.AppendLine("  /// <summary>定长容器按元素编码，不支持单值的 bool 重载。</summary>");
    sb.AppendLine("  /// <param name=\"useBigEndianMode\">不适用。</param>");
    sb.AppendLine("  /// <exception cref=\"NotSupportedException\">总是抛出；仅为在编译期拦截该调用（CS0619）。</exception>");
    sb.AppendLine("  [Obsolete(\"定长容器请使用 ToByteArray(BigAndSmallEndianEncodingMode)；bool 重载是单值扩展，会把容器当作单个值整块变换\", true)]");
    sb.AppendLine("  public byte[] ToByteArray(bool useBigEndianMode) => throw new NotSupportedException();");
    sb.AppendLine();

    sb.AppendLine("  [MethodImpl(MethodImplOptions.AggressiveInlining)]");
    sb.AppendLine(
      $"  public void WriteTo(Span<byte> span, {BigAndSmallEndianEncodingModeEnum} mode = ({BigAndSmallEndianEncodingModeEnum}){encodingMode})");
    sb.AppendLine("  {");
    sb.AppendLine($"    CheckLength(span, Unsafe.SizeOf<{structName}>());");
    if (hasWriteFastPath)
    {
      EmitFastPath(sb, structName, writeBulkLength,
        $"{MemoryMarshal}.AsBytes(CreateReadOnlySpan(in this, 1)).CopyTo(span);");
    }

    sb.AppendLine(writeBuilder.ToString());
    sb.AppendLine("  }");
    sb.AppendLine();

    // readonly struct 没有可写成员，不发射真实现；改为报错占位，拦截会整块变换的泛型扩展。
    if (!model.IsReadonlyStruct)
    {
      sb.AppendLine("  [MethodImpl(MethodImplOptions.AggressiveInlining)]");
      sb.AppendLine(
        $"  public void ReadFromBytes(ReadOnlySpan<byte> data, {BigAndSmallEndianEncodingModeEnum} mode = ({BigAndSmallEndianEncodingModeEnum}){encodingMode})");
      sb.AppendLine("  {");
      sb.AppendLine($"    CheckLength(data, Unsafe.SizeOf<{structName}>());");
      if (hasReadFastPath)
      {
        EmitFastPath(sb, structName, readBulkLength,
          $"this = {MemoryMarshal}.Read<{structName}>(data);");
      }

      sb.AppendLine(readBuilder.ToString());
      sb.AppendLine("  }");
      sb.AppendLine();
    }
    else
    {
      sb.AppendLine("  /// <summary>readonly 容器的字段不可写，不支持原地解码。</summary>");
      sb.AppendLine("  /// <param name=\"data\">不适用。</param>");
      sb.AppendLine("  /// <param name=\"mode\">不适用。</param>");
      sb.AppendLine("  /// <exception cref=\"NotSupportedException\">总是抛出；仅为在编译期拦截该调用（CS0619）。</exception>");
      sb.AppendLine("  [Obsolete(\"readonly 容器的字段不可写，请改用构造器解码；该调用会落到单值扩展把容器整块变换\", true)]");
      sb.AppendLine(
        $"  public void ReadFromBytes(ReadOnlySpan<byte> data, {BigAndSmallEndianEncodingModeEnum} mode = ({BigAndSmallEndianEncodingModeEnum}){encodingMode}) => throw new NotSupportedException();");
      sb.AppendLine();
    }

    // 扩展 API 分支：唯一分支点，包住一个独立方法
    if (model.GenerateExtendedApi)
    {
      EmitExtendedApi(sb, model);
    }

    sb.AppendLine("}");
    if (!isGlobalNamespace)
    {
      sb.AppendLine("}");
    }

    sb.AppendLine("#pragma warning restore CS1591");

    return sb.ToString();
  }

  /// <summary>发射本机编码模式的整块快路径；快路径不可用时整段不发射（产物与旧版本逐字节一致）。</summary>
  private static void EmitFastPath(StringBuilder sb, string structName, int bulkLength, string body)
  {
    sb.AppendLine($"    if (mode == {NativeMode} && Unsafe.SizeOf<{structName}>() == {bulkLength})");
    sb.AppendLine("    {");
    sb.AppendLine("      " + body);
    sb.AppendLine("      return;");
    sb.AppendLine("    }");
    sb.AppendLine();
  }

  /// <summary>发射扩展 API：<c>TryRead</c> / <c>TryWriteTo</c> / <c>ToPooledBytes</c>，以及逐字段具名访问的 <c>View</c>（可读写）与 <c>ReadOnlyView</c>（只读）。</summary>
  /// <remarks>视图内部字段使用保留前缀，避免与用户同名字段相撞 CS0102 / CS0229。</remarks>
  private static void EmitExtendedApi(StringBuilder sb, StructModel model)
  {
    var structName = model.StructName;
    var mode = model.EncodingMode;
    var enumName = BigAndSmallEndianEncodingModeEnum;
    var sizeOf = $"Unsafe.SizeOf<{structName}>()";

    const string PoolType = "Sb.Extensions.System.Buffers.SbArrayPool";
    const string PooledType = "Sb.Extensions.System.PooledBytes";

    var accessible = new List<FieldModel>(model.Fields.Count);
    foreach (var field in model.Fields)
    {
      if (FieldAccess.IsEmittable(field))
      {
        accessible.Add(field);
      }
    }

    sb.AppendLine();
    sb.AppendLine("  /// <summary>尝试从字节数据构造；长度不足时返回 <see langword=\"false\" /> 而不抛异常。</summary>");
    sb.AppendLine("  /// <param name=\"data\">字节数据。</param>");
    sb.AppendLine("  /// <param name=\"value\">构造结果；失败时为默认值。</param>");
    sb.AppendLine("  /// <param name=\"mode\">编码模式。</param>");
    sb.AppendLine(
      $"  public static bool TryRead(ReadOnlySpan<byte> data, out {structName} value, {enumName} mode = ({enumName}){mode})");
    sb.AppendLine("  {");
    sb.AppendLine($"    if (data.Length < {sizeOf})");
    sb.AppendLine("    {");
    sb.AppendLine("      value = default;");
    sb.AppendLine("      return false;");
    sb.AppendLine("    }");
    sb.AppendLine();
    sb.AppendLine($"    value = new {structName}(data, mode);");
    sb.AppendLine("    return true;");
    sb.AppendLine("  }");
    sb.AppendLine();
    sb.AppendLine("  /// <summary>尝试写出到目标缓冲；长度不足时返回 <see langword=\"false\" /> 而不抛异常。</summary>");
    sb.AppendLine("  /// <param name=\"span\">目标缓冲。</param>");
    sb.AppendLine("  /// <param name=\"mode\">编码模式。</param>");
    sb.AppendLine($"  public bool TryWriteTo(Span<byte> span, {enumName} mode = ({enumName}){mode})");
    sb.AppendLine("  {");
    sb.AppendLine($"    if (span.Length < {sizeOf})");
    sb.AppendLine("    {");
    sb.AppendLine("      return false;");
    sb.AppendLine("    }");
    sb.AppendLine();
    sb.AppendLine("    WriteTo(span, mode);");
    sb.AppendLine("    return true;");
    sb.AppendLine("  }");
    sb.AppendLine();
    sb.AppendLine("  /// <summary>写出到池化缓冲；调用方负责释放返回的句柄。</summary>");
    sb.AppendLine("  /// <param name=\"mode\">编码模式。</param>");
    sb.AppendLine("  /// <returns>池化缓冲句柄（其 Length 为有效负载长度，可能小于租借长度）。</returns>");
    sb.AppendLine($"  public {PooledType} ToPooledBytes({enumName} mode = ({enumName}){mode})");
    sb.AppendLine("  {");
    sb.AppendLine($"    var buffer = {PoolType}.Rent({sizeOf});");
    sb.AppendLine("    WriteTo(buffer, mode);");
    sb.AppendLine($"    return new {PooledType}(buffer, {sizeOf});");
    sb.AppendLine("  }");

    // View（可读写，逐字段）
    sb.AppendLine();
    sb.AppendLine("  /// <summary>零拷贝可读写视图：按字段在原地读写。</summary>");
    sb.AppendLine("  public ref struct View");
    sb.AppendLine("  {");
    sb.AppendLine("    private Span<byte> __buffer;");
    sb.AppendLine($"    private readonly {enumName} __mode;");
    sb.AppendLine();
    sb.AppendLine($"    private View(Span<byte> buffer, {enumName} mode)");
    sb.AppendLine("    {");
    sb.AppendLine("      __buffer = buffer;");
    sb.AppendLine("      __mode = mode;");
    sb.AppendLine("    }");
    sb.AppendLine();
    sb.AppendLine("    /// <summary>尝试创建视图（使用特性的默认编码模式）。</summary>");
    sb.AppendLine("    /// <param name=\"buffer\">底层字节缓冲。</param>");
    sb.AppendLine("    /// <param name=\"view\">创建的视图。</param>");
    sb.AppendLine("    public static bool TryCreate(Span<byte> buffer, out View view)");
    sb.AppendLine($"      => TryCreate(buffer, ({enumName}){mode}, out view);");
    sb.AppendLine();
    sb.AppendLine("    /// <summary>");
    sb.AppendLine("    ///   尝试创建视图；缓冲长度不足时返回 <see langword=\"false\" /> 而不抛异常。");
    sb.AppendLine("    /// </summary>");
    sb.AppendLine("    /// <param name=\"buffer\">底层字节缓冲。</param>");
    sb.AppendLine("    /// <param name=\"mode\">编码模式 —— 属性访问器不带参数，故模式由视图携带。</param>");
    sb.AppendLine("    /// <param name=\"view\">创建的视图。</param>");
    sb.AppendLine($"    public static bool TryCreate(Span<byte> buffer, {enumName} mode, out View view)");
    sb.AppendLine("    {");
    sb.AppendLine($"      if (buffer.Length < {sizeOf})");
    sb.AppendLine("      {");
    sb.AppendLine("        view = default;");
    sb.AppendLine("        return false;");
    sb.AppendLine("      }");
    sb.AppendLine();
    sb.AppendLine("      view = new View(buffer, mode);");
    sb.AppendLine("      return true;");
    sb.AppendLine("    }");
    sb.AppendLine();
    sb.AppendLine("    /// <summary>底层原始字节（长度等于整个结构体）。</summary>");
    sb.AppendLine($"    public Span<byte> RawBytes => __buffer[..{sizeOf}];");

    foreach (var field in accessible)
    {
      var slice = $"__buffer.Slice({field.Offset}, {FieldAccess.SizeExpr(field)})";

      sb.AppendLine();
      sb.AppendLine($"    /// <summary>字段 <c>{field.Name}</c>（偏移 {field.Offset}）。</summary>");
      sb.AppendLine($"    public {field.TypeName} {field.Name}");
      sb.AppendLine("    {");
      if (FieldAccess.IsTypeSized(field))
      {
        sb.AppendLine("      get");
        sb.AppendLine("      {");
        sb.AppendLine($"        var value = default({field.TypeName});");
        sb.AppendLine($"        value.ReadFromBytes({slice}, __mode);");
        sb.AppendLine("        return value;");
        sb.AppendLine("      }");
        sb.AppendLine($"      set => value.WriteTo({slice}, __mode);");
      }
      else
      {
        sb.AppendLine($"      get => {slice}.ToT<{field.TypeName}>(__mode);");
        sb.AppendLine($"      set => value.WriteTo<{field.TypeName}>({slice}, __mode);");
      }

      sb.AppendLine("    }");
    }

    sb.AppendLine("  }");

    // ReadOnlyView（只读，逐字段）
    sb.AppendLine();
    sb.AppendLine("  /// <summary>零拷贝只读视图：按字段原地解析。</summary>");
    sb.AppendLine("  public readonly ref struct ReadOnlyView");
    sb.AppendLine("  {");
    sb.AppendLine("    private readonly ReadOnlySpan<byte> __buffer;");
    sb.AppendLine($"    private readonly {enumName} __mode;");
    sb.AppendLine();
    sb.AppendLine($"    private ReadOnlyView(ReadOnlySpan<byte> buffer, {enumName} mode)");
    sb.AppendLine("    {");
    sb.AppendLine("      __buffer = buffer;");
    sb.AppendLine("      __mode = mode;");
    sb.AppendLine("    }");
    sb.AppendLine();
    sb.AppendLine("    /// <summary>尝试创建只读视图（使用特性的默认编码模式）。</summary>");
    sb.AppendLine("    /// <param name=\"buffer\">底层只读字节缓冲。</param>");
    sb.AppendLine("    /// <param name=\"view\">创建的视图。</param>");
    sb.AppendLine("    public static bool TryCreate(ReadOnlySpan<byte> buffer, out ReadOnlyView view)");
    sb.AppendLine($"      => TryCreate(buffer, ({enumName}){mode}, out view);");
    sb.AppendLine();
    sb.AppendLine("    /// <summary>");
    sb.AppendLine("    ///   尝试创建只读视图；缓冲长度不足时返回 <see langword=\"false\" /> 而不抛异常。");
    sb.AppendLine("    /// </summary>");
    sb.AppendLine("    /// <param name=\"buffer\">底层只读字节缓冲。</param>");
    sb.AppendLine("    /// <param name=\"mode\">编码模式 —— 属性访问器不带参数，故模式由视图携带。</param>");
    sb.AppendLine("    /// <param name=\"view\">创建的视图。</param>");
    sb.AppendLine(
      $"    public static bool TryCreate(ReadOnlySpan<byte> buffer, {enumName} mode, out ReadOnlyView view)");
    sb.AppendLine("    {");
    sb.AppendLine($"      if (buffer.Length < {sizeOf})");
    sb.AppendLine("      {");
    sb.AppendLine("        view = default;");
    sb.AppendLine("        return false;");
    sb.AppendLine("      }");
    sb.AppendLine();
    sb.AppendLine("      view = new ReadOnlyView(buffer, mode);");
    sb.AppendLine("      return true;");
    sb.AppendLine("    }");
    sb.AppendLine();
    sb.AppendLine("    /// <summary>底层原始字节（长度等于整个结构体）。</summary>");
    sb.AppendLine($"    public ReadOnlySpan<byte> RawBytes => __buffer[..{sizeOf}];");

    foreach (var field in accessible)
    {
      var slice = $"__buffer.Slice({field.Offset}, {FieldAccess.SizeExpr(field)})";

      sb.AppendLine();
      sb.AppendLine($"    /// <summary>字段 <c>{field.Name}</c>（偏移 {field.Offset}）。</summary>");
      if (FieldAccess.IsTypeSized(field))
      {
        sb.AppendLine($"    public {field.TypeName} {field.Name}");
        sb.AppendLine("    {");
        sb.AppendLine("      get");
        sb.AppendLine("      {");
        sb.AppendLine($"        var value = default({field.TypeName});");
        sb.AppendLine($"        value.ReadFromBytes({slice}, __mode);");
        sb.AppendLine("        return value;");
        sb.AppendLine("      }");
        sb.AppendLine("    }");
      }
      else
      {
        sb.AppendLine($"    public {field.TypeName} {field.Name} => {slice}.ToT<{field.TypeName}>(__mode);");
      }
    }

    sb.AppendLine("  }");
  }
}
