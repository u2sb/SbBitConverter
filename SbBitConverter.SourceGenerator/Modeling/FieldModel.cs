namespace SbBitConverter.SourceGenerator.Modeling;

/// <summary>字段的成员种类。</summary>
internal enum FieldKind : byte
{
  /// <summary>普通实例字段。</summary>
  Field = 0,

  /// <summary>自动属性（<c>[field: FieldOffset]</c>），写入走属性赋值 / 局部临时值。</summary>
  Property = 1,

  /// <summary><c>static</c> / <c>const</c> 字段：不参与实例布局。</summary>
  StaticOrConst = 2
}

/// <summary>一个待读写字段的建模结果，全部成员值可比较。</summary>
/// <remarks>
/// <see cref="TypeName" /> / <see cref="Size" /> 在建模时各算一次并缓存，避免多趟重复调用 <c>ToDisplayString()</c> / <c>SizeOfType</c>；<see cref="IsReadonly" /> 与 <see cref="CanWriteOnRead" /> 描述写入场景是否可用。
/// </remarks>
internal readonly record struct FieldModel(
  string Name,
  string TypeName,
  int Offset,
  SizeState Size,
  string? WriteTargetName = null,
  FieldKind Kind = FieldKind.Field,
  bool IsReadonly = false,
  bool CanWriteInConstructor = true,
  bool CanWriteOnRead = true,
  LocationInfo? Location = null,
  bool IsSizeTrapType = false,
  TypeSizedAccess Access = TypeSizedAccess.InstanceReadFromBytes,
  bool IsUnattributedComposite = false)
{
  /// <summary>写入目标名（<c>this.{WriteTarget}</c>）。</summary>
  public string WriteTarget => WriteTargetName ?? Name;
}
