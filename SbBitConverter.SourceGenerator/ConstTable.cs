namespace SbBitConverter.SourceGenerator;

internal static class ConstTable
{
  public const string StructLayoutAttributeName = "System.Runtime.InteropServices.StructLayoutAttribute";
  public const string FieldOffsetAttributeName = "System.Runtime.InteropServices.FieldOffsetAttribute";

  /// <summary>
  ///   短名，用于零分配预筛（<c>AttributeClass.Name</c> 是属性访问，不分配），
  ///   仅在命中后才调用昂贵的 <c>ToDisplayString()</c> 做精确比对。
  /// </summary>
  public const string StructLayoutAttributeShortName = "StructLayoutAttribute";

  /// <inheritdoc cref="StructLayoutAttributeShortName" />
  public const string FieldOffsetAttributeShortName = "FieldOffsetAttribute";

  public const string SbBitConverterArrayAttributeName =
    "SbBitConverter.Attributes.SbBitConverterArrayAttribute";

  public const string SbBitConverterStructAttributeName =
    "SbBitConverter.Attributes.SbBitConverterStructAttribute";

  /// <summary>
  ///   <c>[SbBitConverterArray]</c> 的短名，用途见 <see cref="StructLayoutAttributeShortName" />。
  /// </summary>
  public const string SbBitConverterArrayAttributeShortName = "SbBitConverterArrayAttribute";

  /// <inheritdoc cref="SbBitConverterArrayAttributeShortName" />
  public const string SbBitConverterStructAttributeShortName = "SbBitConverterStructAttribute";

  public const string BigAndSmallEndianEncodingModeEnum =
    "Sb.Extensions.System.BigAndSmallEndianEncodingMode";

  /// <summary>生成文件的 hint 名后缀。</summary>
  public const string ArrayHintSuffix = "_SbBitConverterArray.g.cs";

  /// <inheritdoc cref="ArrayHintSuffix" />
  public const string StructHintSuffix = "_SbBitConverterStruct.g.cs";

  /// <summary><c>[SbBitConverterArray]</c> 的命名参数名。</summary>
  public const string ElementSizeArgumentName = "ElementSize";

  /// <summary>两个标记特性共有的命名参数名：是否生成扩展 API。</summary>
  /// <remarks>按名字读取，缺失该参数时退化为不生成扩展 API。</remarks>
  public const string GenerateExtendedApiArgumentName = "GenerateExtendedApi";

  // 增量步骤跟踪名，用于增量性测试定位步骤。

  public const string PointerSizeTrackingName = "PointerSize";
  public const string ArrayModelTrackingName = "ArrayModel";
  public const string StructModelTrackingName = "StructModel";
}
