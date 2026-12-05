namespace SbBitConverter.SourceGenerator.Modeling;

/// <summary><c>[SbBitConverterStruct]</c> 的建模结果，只含可比较的值类型成员。</summary>
/// <remarks>名称字段已做关键字转义；只读结构体不发射 <c>ReadFromBytes</c>；指针宽度类型字段在 AnyCpu 下报 SBBIT0015；记录结构体的生成分部需带 <c>record</c> 关键字。</remarks>
internal sealed record StructModel(
  string HintName,
  string StructName,
  string NamespaceName,
  bool IsGlobalNamespace,
  int EncodingMode,
  EquatableArray<FieldModel> Fields,
  bool GenerateExtendedApi,
  bool IsReadonlyStruct = false,
  bool IsRecordStruct = false,
  bool UsesPointerWidth = false,
  LocationInfo? TypeLocation = null);
