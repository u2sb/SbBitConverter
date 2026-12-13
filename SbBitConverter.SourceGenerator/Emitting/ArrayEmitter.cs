using System;
using System.Text;
using SbBitConverter.SourceGenerator.Modeling;
using static SbBitConverter.SourceGenerator.ConstTable;

namespace SbBitConverter.SourceGenerator.Emitting;

/// <summary><c>[SbBitConverterArray]</c> 的代码发射器：纯函数，模型 + 指针宽度生成源码文本。</summary>
/// <remarks>自定义元素（非基元）的写站点不能带显式类型实参：否则重载解析落到运行库的整块翻转泛型扩展，与逐字段读路径不对称，ABCD/BADC 下静默错字节；基元分支不适用该约束。</remarks>
internal static class ArrayEmitter
{
  /// <summary>生成源码。</summary>
  /// <param name="model">建模结果。</param>
  /// <param name="pointerSize">目标平台指针宽度，用于解析 <c>IntPtr</c>/<c>UIntPtr</c> 元素的尺寸。</param>
  public static string Emit(ArrayModel model, int pointerSize)
  {
    var structName = model.StructName;
    var isGlobalNamespace = model.IsGlobalNamespace;
    var namespaceName = model.NamespaceName;
    var elementTypeName = model.ElementTypeName;
    var elementSize = SizeResolver.Resolve(model.ElementSize, pointerSize);
    var hasStructLayoutAttribute = model.HasStructLayoutAttribute;
    var isReadonlyStruct = model.IsReadonlyStruct;
    var length = model.Length;
    var mode = model.Mode;

    // 元素尺寸来自显式声明而实际尺寸运行期才知（自定义 struct / 指针宽度）时，生成运行期守卫：
    // Unsafe.SizeOf 是 JIT 常量，尺寸一致时该分支整体消除。
    var needsElementSizeGuard = !model.IsBaseType || model.UsesPointerWidth;
    // 没有实例 ReadFromBytes 但提供序列化构造器的元素，读取改走构造器，避免整块变换。
    var isConstructorElement = model.ElementAccess == TypeSizedAccess.Constructor;

    var readonlyPrefix = isReadonlyStruct ? "readonly " : string.Empty;
    var spanPrefix = isReadonlyStruct ? "ReadOnly" : string.Empty;

    // 构造函数里需要一个可写 Span：readonly struct 的 _item0 是 readonly 字段，需用 Unsafe.AsRef 绕开只读性。
    var writableAnchor = isReadonlyStruct
      ? $"CreateSpan(ref Unsafe.AsRef(in _item0), {length})"
      : $"CreateSpan(ref _item0, {length})";

    var sb = new StringBuilder();
    EmitPreamble.Write(sb, includeInteropServices: true);

    if (!isGlobalNamespace)
    {
      sb.AppendLine($"namespace {namespaceName}");
      sb.AppendLine("{");
    }

    if (!hasStructLayoutAttribute)
    {
      var pack = ComputePack(elementSize);
      sb.AppendLine(
        $"[StructLayout(LayoutKind.Explicit, Pack = {pack}, Size = {elementSize * length})]");
    }

    sb.AppendLine(model.IsRecordStruct ? $"partial record struct {structName}" : $"partial struct {structName}");
    sb.AppendLine("{");

    // ── 构造函数 ──
    sb.AppendLine(
      $"  public {structName}(ReadOnlySpan<byte> data, {BigAndSmallEndianEncodingModeEnum} mode = ({BigAndSmallEndianEncodingModeEnum}){mode})");
    sb.AppendLine("  {");
    sb.AppendLine($"    CheckLength(data, Unsafe.SizeOf<{structName}>());");
    if (needsElementSizeGuard)
    {
      EmitElementSizeGuard(sb, elementTypeName, elementSize);
    }

    if (model.IsBaseType)
    {
      // 基元元素：整体 memcpy + 按元素尺寸就地转换，mode 分派只做一次。
      sb.AppendLine($"    ReadBulk(data, {writableAnchor}, {elementSize}, mode);");
    }
    else
    {
      // 自定义元素：逐元素构造或调用其自身的 ReadFromBytes。
      sb.AppendLine($"    var items = {writableAnchor};");
      sb.AppendLine($"    for (var i = 0; i < {length}; i++)");
      sb.AppendLine("    {");
      sb.AppendLine(isConstructorElement
        // readonly 容器与可变容器走同一写路径：构造函数已用 Unsafe.AsRef 取得可写 Span。
        ? $"      items[i] = new {elementTypeName}(data.Slice(i * {elementSize}, {elementSize}), mode);"
        // readonly 容器与可变容器走同一写路径：构造函数已用 Unsafe.AsRef 取得可写 Span，
        // items[i] = default; items[i].ReadFromBytes(...) 同样合法。
        : $"      items[i] = default; items[i].ReadFromBytes(data.Slice(i * {elementSize}, {elementSize}), mode);");
      sb.AppendLine("    }");
    }

    sb.AppendLine("  }");
    sb.AppendLine();

    // ── 唯一锚点字段 ──
    sb.AppendLine($"  [FieldOffset(0)]private {readonlyPrefix}{elementTypeName} _item0;");
    sb.AppendLine();

    // ── 序列化 ──
    sb.AppendLine("  [MethodImpl(MethodImplOptions.AggressiveInlining)]");
    sb.AppendLine(
      $"  public byte[] ToByteArray({BigAndSmallEndianEncodingModeEnum} mode = ({BigAndSmallEndianEncodingModeEnum}){mode})");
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
      $"  public void WriteTo(Span<byte> span, {BigAndSmallEndianEncodingModeEnum} mode = ({BigAndSmallEndianEncodingModeEnum}){mode})");
    sb.AppendLine("  {");
    sb.AppendLine($"    CheckLength(span, Unsafe.SizeOf<{structName}>());");
    if (needsElementSizeGuard)
    {
      EmitElementSizeGuard(sb, elementTypeName, elementSize);
    }

    if (model.IsBaseType)
    {
      // WriteBulk 必须写出显式类型实参：T 只用于 ReadOnlySpan<T> 参数，C# 12 / Roslyn 4.8
      // 无法从 Span<T> 推断 ReadOnlySpan<T>（CS0411），而生成器最低支持 Roslyn 4.8 宿主。
      sb.AppendLine($"    WriteBulk<{elementTypeName}>(AsSpan(), span, {elementSize}, mode);");
    }
    else
    {
      sb.AppendLine("    var items = AsSpan();");
      sb.AppendLine($"    for (var i = 0; i < {length}; i++)");
      sb.AppendLine("    {");
      sb.AppendLine(
        // 自定义元素的写站点不带显式类型实参（见类文档）。
        $"      items[i].WriteTo(span.Slice(i * {elementSize}, {elementSize}), mode);");
      sb.AppendLine("    }");
    }

    sb.AppendLine("  }");
    sb.AppendLine();

    if (!isReadonlyStruct)
    {
      sb.AppendLine("  [MethodImpl(MethodImplOptions.AggressiveInlining)]");
      sb.AppendLine(
        $"  public void ReadFromBytes(ReadOnlySpan<byte> data, {BigAndSmallEndianEncodingModeEnum} mode = ({BigAndSmallEndianEncodingModeEnum}){mode})");
      sb.AppendLine("  {");
      sb.AppendLine($"    CheckLength(data, Unsafe.SizeOf<{structName}>());");
      if (needsElementSizeGuard)
      {
        EmitElementSizeGuard(sb, elementTypeName, elementSize);
      }

      if (model.IsBaseType)
      {
        sb.AppendLine($"    ReadBulk(data, AsSpan(), {elementSize}, mode);");
      }
      else
      {
        sb.AppendLine("    var items = AsSpan();");
        sb.AppendLine($"    for (var i = 0; i < {length}; i++)");
        sb.AppendLine("    {");
        sb.AppendLine(isConstructorElement
          ? $"      items[i] = new {elementTypeName}(data.Slice(i * {elementSize}, {elementSize}), mode);"
          : $"      items[i].ReadFromBytes(data.Slice(i * {elementSize}, {elementSize}), mode);");
        sb.AppendLine("    }");
      }

      sb.AppendLine("  }");
      sb.AppendLine();
    }
    else
    {
      // readonly 容器没有可写路径，不发射真实现；改为报错占位，拦截会整块变换的泛型扩展。
      sb.AppendLine("  /// <summary>readonly 容器的元素不可写，不支持原地解码。</summary>");
      sb.AppendLine("  /// <param name=\"data\">不适用。</param>");
      sb.AppendLine("  /// <param name=\"mode\">不适用。</param>");
      sb.AppendLine("  /// <exception cref=\"NotSupportedException\">总是抛出；仅为在编译期拦截该调用（CS0619）。</exception>");
      sb.AppendLine("  [Obsolete(\"readonly 容器的元素不可写，请改用构造器解码；该调用会落到单值扩展把容器整块变换\", true)]");
      sb.AppendLine(
        $"  public void ReadFromBytes(ReadOnlySpan<byte> data, {BigAndSmallEndianEncodingModeEnum} mode = ({BigAndSmallEndianEncodingModeEnum}){mode}) => throw new NotSupportedException();");
      sb.AppendLine();
    }

    // ── 成员 ──
    sb.AppendLine($"  public int Length => {length};");
    sb.AppendLine($"  public int Count => {length};");
    sb.AppendLine();
    sb.AppendLine($"  public ref {readonlyPrefix}{elementTypeName} this[int index]");
    sb.AppendLine("  {");
    sb.AppendLine("    [MethodImpl(MethodImplOptions.AggressiveInlining)]");
    sb.AppendLine("    get");
    sb.AppendLine("    {");
    sb.AppendLine("      return ref AsSpan()[index];");
    sb.AppendLine("    }");
    sb.AppendLine("  }");
    sb.AppendLine();

    sb.AppendLine("  [MethodImpl(MethodImplOptions.AggressiveInlining)]");
    sb.AppendLine($"  public {spanPrefix}Span<{elementTypeName}> AsSpan()");
    sb.AppendLine("  {");
    if (needsElementSizeGuard)
    {
      EmitElementSizeGuard(sb, elementTypeName, elementSize);
    }

    sb.AppendLine($"    return Create{spanPrefix}Span({(isReadonlyStruct ? "in" : "ref")} _item0, {length});");
    sb.AppendLine("  }");
    sb.AppendLine();

    sb.AppendLine("  [MethodImpl(MethodImplOptions.AggressiveInlining)]");
    sb.AppendLine($"  public {spanPrefix}Span<{elementTypeName}> Slice(int start, int length)");
    sb.AppendLine("  {");
    // 与 Span.Slice 语义一致：Slice(Length, 0) 返回空切片而不是抛 IndexOutOfRange，
    // 越界时 ParamName 指向真正失败的参数（start / length）。BCL 已给出正确行为，直接复用。
    sb.AppendLine("    return AsSpan().Slice(start, length);");
    sb.AppendLine("  }");
    sb.AppendLine();

    // additive 扩展 API：唯一分支点，包住一个独立方法。
    if (model.GenerateExtendedApi)
    {
      EmitExtendedApi(sb, model, elementSize, needsElementSizeGuard, isConstructorElement);
    }

    sb.AppendLine("}");
    if (!isGlobalNamespace)
    {
      sb.AppendLine("}");
    }

    sb.AppendLine("#pragma warning restore CS1591");
    return sb.ToString();
  }

  /// <summary>additive 扩展 API 的唯一入口，由 <see cref="Emit" /> 中的单个 <c>if</c> 调用。</summary>
  /// <remarks>关闭开关时既有发射逻辑不受影响，产物与无扩展 API 时逐字节一致。</remarks>
  private static void EmitExtendedApi(
    StringBuilder sb,
    ArrayModel model,
    int elementSize,
    bool needsElementSizeGuard,
    bool isConstructorElement)
  {
    var structName = model.StructName;
    var elementTypeName = model.ElementTypeName;
    var length = model.Length;
    var mode = model.Mode;
    var enumName = BigAndSmallEndianEncodingModeEnum;
    var sizeOf = $"Unsafe.SizeOf<{structName}>()";

    // 全限定名：生成文件的 using 集合固定，新增功能不引入新 using。
    const string PoolType = "Sb.Extensions.System.Buffers.SbArrayPool";
    const string PooledType = "Sb.Extensions.System.PooledBytes";

    var isBaseType = model.IsBaseType;

    // 非抛异常读取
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

    // 非抛异常写出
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

    // 池化写出
    sb.AppendLine("  /// <summary>");
    sb.AppendLine("  ///   写出到池化缓冲；调用方负责释放返回的句柄。");
    sb.AppendLine("  /// </summary>");
    sb.AppendLine("  /// <param name=\"mode\">编码模式。</param>");
    sb.AppendLine("  /// <returns>池化缓冲句柄（其 Length 为有效负载长度，可能小于租借长度）。</returns>");
    sb.AppendLine($"  public {PooledType} ToPooledBytes({enumName} mode = ({enumName}){mode})");
    sb.AppendLine("  {");
    sb.AppendLine($"    var buffer = {PoolType}.Rent({sizeOf});");
    sb.AppendLine("    WriteTo(buffer, mode);");
    sb.AppendLine($"    return new {PooledType}(buffer, {sizeOf});");
    sb.AppendLine("  }");

    // 可读写零拷贝视图
    sb.AppendLine();
    sb.AppendLine("  /// <summary>");
    sb.AppendLine($"  ///   零拷贝可读写视图：直接在本缓冲区上原地读写 {length} 个 <c>{elementTypeName}</c> 元素。");
    sb.AppendLine("  /// </summary>");
    sb.AppendLine("  public ref struct View");
    sb.AppendLine("  {");
    sb.AppendLine("    private Span<byte> __buffer;");
    sb.AppendLine();
    sb.AppendLine("    private View(Span<byte> buffer) => __buffer = buffer;");
    sb.AppendLine();
    sb.AppendLine("    /// <summary>尝试创建视图；缓冲长度不足时返回 <see langword=\"false\" /> 而不抛异常。</summary>");
    sb.AppendLine("    /// <param name=\"buffer\">底层字节缓冲。</param>");
    sb.AppendLine("    /// <param name=\"view\">创建的视图。</param>");
    sb.AppendLine("    public static bool TryCreate(Span<byte> buffer, out View view)");
    sb.AppendLine("    {");
    if (needsElementSizeGuard)
    {
      EmitElementSizeGuard(sb, elementTypeName, elementSize, "      ");
    }

    sb.AppendLine($"      if (buffer.Length < {sizeOf})");
    sb.AppendLine("      {");
    sb.AppendLine("        view = default;");
    sb.AppendLine("        return false;");
    sb.AppendLine("      }");
    sb.AppendLine();
    sb.AppendLine("      view = new View(buffer);");
    sb.AppendLine("      return true;");
    sb.AppendLine("    }");
    sb.AppendLine();
    sb.AppendLine("    /// <summary>元素个数。</summary>");
    sb.AppendLine($"    public int Length => {length};");
    sb.AppendLine();
    sb.AppendLine("    /// <summary>单元素字节数。</summary>");
    sb.AppendLine($"    public int ElementSize => {elementSize};");
    sb.AppendLine();
    sb.AppendLine("    /// <summary>底层原始字节（长度等于整个负载）。</summary>");
    sb.AppendLine($"    public Span<byte> RawBytes => __buffer[..{sizeOf}];");
    sb.AppendLine();
    sb.AppendLine("    /// <summary>");
    sb.AppendLine("    ///   本机字节序下的零拷贝元素视图。");
    sb.AppendLine("    ///   <para>");
    sb.AppendLine("    ///     ⚠️ 仅当缓冲内容为**默认编码模式**且 <c>BitConverter.IsLittleEndian</c> 时语义正确；");
    sb.AppendLine("    ///     其他编码模式请用 <c>Get</c>/<c>Set</c>。");
    sb.AppendLine("    ///   </para>");
    sb.AppendLine("    /// </summary>");
    sb.AppendLine(
      $"    public Span<{elementTypeName}> AsNativeSpan() => MemoryMarshal.Cast<byte, {elementTypeName}>(__buffer[..{sizeOf}]);");
    sb.AppendLine();
    sb.AppendLine("    /// <summary>按指定编码模式读取单个元素（零分配）。</summary>");
    sb.AppendLine("    /// <param name=\"index\">元素下标。</param>");
    sb.AppendLine("    /// <param name=\"mode\">编码模式。</param>");
    sb.AppendLine("    /// <exception cref=\"ArgumentOutOfRangeException\">下标越界。</exception>");
    sb.AppendLine($"    public {elementTypeName} Get(int index, {enumName} mode = ({enumName}){mode})");
    sb.AppendLine("    {");
    sb.AppendLine($"      if ((uint)index >= {length})");
    sb.AppendLine("      {");
    sb.AppendLine("        throw new ArgumentOutOfRangeException(nameof(index));");
    sb.AppendLine("      }");
    sb.AppendLine();
    if (isBaseType)
    {
      sb.AppendLine($"      return __buffer.Slice(index * {elementSize}, {elementSize}).ToT<{elementTypeName}>(mode);");
    }
    else if (isConstructorElement)
    {
      sb.AppendLine(
        $"      var value = new {elementTypeName}(__buffer.Slice(index * {elementSize}, {elementSize}), mode);");
      sb.AppendLine("      return value;");
    }
    else
    {
      sb.AppendLine($"      var value = default({elementTypeName});");
      sb.AppendLine($"      value.ReadFromBytes(__buffer.Slice(index * {elementSize}, {elementSize}), mode);");
      sb.AppendLine("      return value;");
    }

    sb.AppendLine("    }");
    sb.AppendLine();
    sb.AppendLine("    /// <summary>按指定编码模式写入单个元素（零分配）。</summary>");
    sb.AppendLine("    /// <param name=\"index\">元素下标。</param>");
    sb.AppendLine("    /// <param name=\"value\">写入值。</param>");
    sb.AppendLine("    /// <param name=\"mode\">编码模式。</param>");
    sb.AppendLine("    /// <exception cref=\"ArgumentOutOfRangeException\">下标越界。</exception>");
    sb.AppendLine($"    public void Set(int index, {elementTypeName} value, {enumName} mode = ({enumName}){mode})");
    sb.AppendLine("    {");
    sb.AppendLine($"      if ((uint)index >= {length})");
    sb.AppendLine("      {");
    sb.AppendLine("        throw new ArgumentOutOfRangeException(nameof(index));");
    sb.AppendLine("      }");
    sb.AppendLine();
    if (isBaseType)
    {
      // 方向易错：`Span<byte>.WriteTo<T>(ref T destination, mode)` 是从 span 读入 destination；
      // 把元素写入 span 要用 value 作接收者的重载（与容器 WriteTo 路径同形）。
      sb.AppendLine(
        $"      value.WriteTo<{elementTypeName}>(__buffer.Slice(index * {elementSize}, {elementSize}), mode);");
    }
    else
    {
      // 自定义元素的写站点不带显式类型实参（见类文档）。
      sb.AppendLine($"      value.WriteTo(__buffer.Slice(index * {elementSize}, {elementSize}), mode);");
    }

    sb.AppendLine("    }");
    sb.AppendLine();
    sb.AppendLine("    /// <summary>");
    sb.AppendLine("    ///   把本视图缓冲按编码模式**解码**到本机布局的目标缓冲");
    sb.AppendLine("    ///   （等价于容器的 <c>ReadFromBytes</c>，复用运行时整体路径）。");
    sb.AppendLine("    /// </summary>");
    sb.AppendLine("    /// <param name=\"destination\">目标缓冲（长度不小于 <c>Unsafe.SizeOf&lt;T&gt;()</c>）。</param>");
    sb.AppendLine("    /// <param name=\"mode\">编码模式。</param>");
    sb.AppendLine($"    public void CopyTo(Span<byte> destination, {enumName} mode = ({enumName}){mode})");
    sb.AppendLine("    {");
    if (isBaseType)
    {
      sb.AppendLine(
        $"      WriteBulk<{elementTypeName}>(MemoryMarshal.Cast<byte, {elementTypeName}>(__buffer[..{sizeOf}]), destination, {elementSize}, mode);");
    }
    else
    {
      sb.AppendLine($"      var items = MemoryMarshal.Cast<byte, {elementTypeName}>(__buffer[..{sizeOf}]);");
      sb.AppendLine($"      for (var i = 0; i < {length}; i++)");
      sb.AppendLine("      {");
      sb.AppendLine($"        items[i].WriteTo(destination.Slice(i * {elementSize}, {elementSize}), mode);");
      sb.AppendLine("      }");
    }

    sb.AppendLine("    }");
    sb.AppendLine();
    sb.AppendLine("    /// <summary>");
    sb.AppendLine("    ///   把**本机布局**的源负载按编码模式**编码**进本视图缓冲");
    sb.AppendLine("    ///   （等价于容器的 <c>WriteTo</c>，复用运行时整体路径）。");
    sb.AppendLine("    /// </summary>");
    sb.AppendLine("    /// <param name=\"source\">源负载（本机布局）。</param>");
    sb.AppendLine("    /// <param name=\"mode\">编码模式。</param>");
    sb.AppendLine($"    public void CopyFrom(ReadOnlySpan<byte> source, {enumName} mode = ({enumName}){mode})");
    sb.AppendLine("    {");
    if (isBaseType)
    {
      sb.AppendLine(
        $"      ReadBulk(source, MemoryMarshal.Cast<byte, {elementTypeName}>(__buffer[..{sizeOf}]), {elementSize}, mode);");
    }
    else
    {
      sb.AppendLine($"      var items = MemoryMarshal.Cast<byte, {elementTypeName}>(__buffer[..{sizeOf}]);");
      sb.AppendLine($"      for (var i = 0; i < {length}; i++)");
      sb.AppendLine("      {");
      sb.AppendLine(isConstructorElement
        ? $"        items[i] = new {elementTypeName}(source.Slice(i * {elementSize}, {elementSize}), mode);"
        : $"        items[i] = default; items[i].ReadFromBytes(source.Slice(i * {elementSize}, {elementSize}), mode);");
      sb.AppendLine("      }");
    }

    sb.AppendLine("    }");
    sb.AppendLine("  }");

    // 只读零拷贝视图
    sb.AppendLine();
    sb.AppendLine("  /// <summary>");
    sb.AppendLine($"  ///   零拷贝只读视图：在只读缓冲上原地解析 {length} 个 <c>{elementTypeName}</c> 元素。");
    sb.AppendLine("  /// </summary>");
    sb.AppendLine("  public readonly ref struct ReadOnlyView");
    sb.AppendLine("  {");
    sb.AppendLine("    private readonly ReadOnlySpan<byte> __buffer;");
    sb.AppendLine();
    sb.AppendLine("    private ReadOnlyView(ReadOnlySpan<byte> buffer) => __buffer = buffer;");
    sb.AppendLine();
    sb.AppendLine("    /// <summary>尝试创建只读视图；缓冲长度不足时返回 <see langword=\"false\" /> 而不抛异常。</summary>");
    sb.AppendLine("    /// <param name=\"buffer\">底层只读字节缓冲。</param>");
    sb.AppendLine("    /// <param name=\"view\">创建的视图。</param>");
    sb.AppendLine("    public static bool TryCreate(ReadOnlySpan<byte> buffer, out ReadOnlyView view)");
    sb.AppendLine("    {");
    if (needsElementSizeGuard)
    {
      EmitElementSizeGuard(sb, elementTypeName, elementSize, "      ");
    }

    sb.AppendLine($"      if (buffer.Length < {sizeOf})");
    sb.AppendLine("      {");
    sb.AppendLine("        view = default;");
    sb.AppendLine("        return false;");
    sb.AppendLine("      }");
    sb.AppendLine();
    sb.AppendLine("      view = new ReadOnlyView(buffer);");
    sb.AppendLine("      return true;");
    sb.AppendLine("    }");
    sb.AppendLine();
    sb.AppendLine("    /// <summary>元素个数。</summary>");
    sb.AppendLine($"    public int Length => {length};");
    sb.AppendLine();
    sb.AppendLine("    /// <summary>单元素字节数。</summary>");
    sb.AppendLine($"    public int ElementSize => {elementSize};");
    sb.AppendLine();
    sb.AppendLine("    /// <summary>底层原始字节（长度等于整个负载）。</summary>");
    sb.AppendLine($"    public ReadOnlySpan<byte> RawBytes => __buffer[..{sizeOf}];");
    sb.AppendLine();
    sb.AppendLine("    /// <summary>");
    sb.AppendLine("    ///   本机字节序下的零拷贝元素视图。");
    sb.AppendLine("    ///   <para>");
    sb.AppendLine("    ///     ⚠️ 仅当缓冲内容为**默认编码模式**且 <c>BitConverter.IsLittleEndian</c> 时语义正确；");
    sb.AppendLine("    ///     其他编码模式请用 <c>Get</c>。");
    sb.AppendLine("    ///   </para>");
    sb.AppendLine("    /// </summary>");
    sb.AppendLine(
      $"    public ReadOnlySpan<{elementTypeName}> AsNativeSpan() => MemoryMarshal.Cast<byte, {elementTypeName}>(__buffer[..{sizeOf}]);");
    sb.AppendLine();
    sb.AppendLine("    /// <summary>按指定编码模式读取单个元素（零分配）。</summary>");
    sb.AppendLine("    /// <param name=\"index\">元素下标。</param>");
    sb.AppendLine("    /// <param name=\"mode\">编码模式。</param>");
    sb.AppendLine("    /// <exception cref=\"ArgumentOutOfRangeException\">下标越界。</exception>");
    sb.AppendLine($"    public {elementTypeName} Get(int index, {enumName} mode = ({enumName}){mode})");
    sb.AppendLine("    {");
    sb.AppendLine($"      if ((uint)index >= {length})");
    sb.AppendLine("      {");
    sb.AppendLine("        throw new ArgumentOutOfRangeException(nameof(index));");
    sb.AppendLine("      }");
    sb.AppendLine();
    if (isBaseType)
    {
      sb.AppendLine($"      return __buffer.Slice(index * {elementSize}, {elementSize}).ToT<{elementTypeName}>(mode);");
    }
    else if (isConstructorElement)
    {
      sb.AppendLine(
        $"      var value = new {elementTypeName}(__buffer.Slice(index * {elementSize}, {elementSize}), mode);");
      sb.AppendLine("      return value;");
    }
    else
    {
      sb.AppendLine($"      var value = default({elementTypeName});");
      sb.AppendLine($"      value.ReadFromBytes(__buffer.Slice(index * {elementSize}, {elementSize}), mode);");
      sb.AppendLine("      return value;");
    }

    sb.AppendLine("    }");
    sb.AppendLine();
    sb.AppendLine("    /// <summary>");
    sb.AppendLine("    ///   把本视图缓冲按编码模式**解码**到本机布局的目标缓冲");
    sb.AppendLine("    ///   （等价于容器的 <c>ReadFromBytes</c>）。");
    sb.AppendLine("    /// </summary>");
    sb.AppendLine("    /// <param name=\"destination\">目标缓冲（长度不小于 <c>Unsafe.SizeOf&lt;T&gt;()</c>）。</param>");
    sb.AppendLine("    /// <param name=\"mode\">编码模式。</param>");
    sb.AppendLine($"    public void CopyTo(Span<byte> destination, {enumName} mode = ({enumName}){mode})");
    sb.AppendLine("    {");
    if (isBaseType)
    {
      sb.AppendLine(
        $"      WriteBulk<{elementTypeName}>(MemoryMarshal.Cast<byte, {elementTypeName}>(__buffer[..{sizeOf}]), destination, {elementSize}, mode);");
    }
    else
    {
      sb.AppendLine($"      var items = MemoryMarshal.Cast<byte, {elementTypeName}>(__buffer[..{sizeOf}]);");
      sb.AppendLine($"      for (var i = 0; i < {length}; i++)");
      sb.AppendLine("      {");
      sb.AppendLine($"        items[i].WriteTo(destination.Slice(i * {elementSize}, {elementSize}), mode);");
      sb.AppendLine("      }");
    }

    sb.AppendLine("    }");
    sb.AppendLine("  }");
  }

  /// <summary>发射元素尺寸运行期守卫：实际尺寸与 ElementSize 配置不一致时抛出，防止容器越界。</summary>
  /// <remarks><c>Unsafe.SizeOf</c> 是 JIT 常量，尺寸一致时该分支整体消除。</remarks>
  private static void EmitElementSizeGuard(StringBuilder sb, string elementTypeName, int elementSize, string indent = "    ")
  {
    sb.AppendLine($"{indent}if (Unsafe.SizeOf<{elementTypeName}>() != {elementSize})");
    sb.AppendLine(indent + "{");
    sb.AppendLine(
      $"{indent}  throw new InvalidOperationException($\"元素实际尺寸 {{Unsafe.SizeOf<{elementTypeName}>()}} 与 ElementSize 配置 {elementSize} 不一致，容器布局与元素视图不符\");");
    sb.AppendLine(indent + "}");
    sb.AppendLine();
  }

  /// <summary>按元素尺寸取 <c>StructLayout.Pack</c>（与原实现一致：取 elementSize 的最大 2 的幂因子，上限 128）。</summary>
  private static int ComputePack(int elementSize)
  {
    if (elementSize % 128 == 0)
    {
      return 128;
    }

    if (elementSize % 64 == 0)
    {
      return 64;
    }

    if (elementSize % 32 == 0)
    {
      return 32;
    }

    if (elementSize % 16 == 0)
    {
      return 16;
    }

    if (elementSize % 8 == 0)
    {
      return 8;
    }

    if (elementSize % 4 == 0)
    {
      return 4;
    }

    return elementSize % 2 == 0 ? 2 : 1;
  }
}
