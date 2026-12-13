namespace SbBitConverter.SourceGenerator.Modeling;

/// <summary><c>[SbBitConverterArray]</c> 的建模结果：只含可比较的基元或字符串值，可直接作为增量生成器缓存键。</summary>
/// <remarks>名称字段已做关键字转义，全局命名空间时为空串；<see cref="ElementSize" /> 为校验后的编译期常量；<see cref="GenerateExtendedApi" /> 参与相等性，切换即令缓存失效。</remarks>
internal sealed record ArrayModel(
  string HintName,
  string StructName,
  string NamespaceName,
  bool IsGlobalNamespace,
  string ElementTypeName,
  int ElementSize,
  int Length,
  int Mode,
  bool HasStructLayoutAttribute,
  bool IsReadonlyStruct,
  bool IsBaseType,
  bool GenerateExtendedApi,
  bool UsesPointerWidth = false,
  LocationInfo? TypeLocation = null,
  bool IsRecordStruct = false,
  TypeSizedAccess ElementAccess = TypeSizedAccess.InstanceReadFromBytes);
