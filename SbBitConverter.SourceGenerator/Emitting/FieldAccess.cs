using System;
using System.Collections.Generic;
using SbBitConverter.SourceGenerator.Modeling;

namespace SbBitConverter.SourceGenerator.Emitting;

/// <summary>字段读写的唯一实现。</summary>
/// <remarks>
///   尺寸表达式：已知尺寸写数字，平台指针与 <see cref="SizeChannel.UnsafeSizeOf" /> 写 <c>Unsafe.SizeOf&lt;T&gt;()</c>。
///   属性的 <c>ReadFromBytes</c> 需可写 ref 接收者（CS0206），先读入局部临时值再赋值；只读字段的 <c>ReadFromBytes</c> 不发射。
///   运行期尺寸的自定义 struct 按 <see cref="TypeSizedAccess" /> 分流读取方式：实例方法 / 构造器 / 泛型扩展。
/// </remarks>
internal static class FieldAccess
{
  /// <summary>该成员是否参与生成代码：静态/const、尺寸不可用或完全不可写的成员不参与。</summary>
  public static bool IsEmittable(FieldModel field)
    => field.Kind != FieldKind.StaticOrConst
       && field.Size.IsUsable
       && field.Size.IsStructFieldEmittable
       && (field.CanWriteInConstructor || field.CanWriteOnRead);

  /// <summary>写入目标：<c>this.{WriteTarget}</c>。</summary>
  public static string Target(FieldModel field) => "this." + field.WriteTarget;

  /// <summary>切片长度表达式。</summary>
  public static string SizeExpr(FieldModel field)
    => field.Size.Kind == SizeKind.Known
      ? field.Size.Bytes.ToString()
      : $"Unsafe.SizeOf<{field.TypeName}>()";

  /// <summary>是否走“元素自身 <c>ReadFromBytes</c>”的两段式路径（自定义 unmanaged struct）。</summary>
  public static bool IsTypeSized(FieldModel field)
    => field.Size.Kind == SizeKind.RuntimeDetermined && field.Size.Channel == SizeChannel.UnsafeSizeOf;

  /// <summary>判定满足谓词的字段是否以已知尺寸连续覆盖 <c>[0, 总长)</c>；成立时给出总长（整块快路径的条件）。</summary>
  /// <remarks>要求全部尺寸编译期已知、无间隙、无重叠、起点为 0；任一不满足即禁用快路径，保持逐字段语义。</remarks>
  public static bool HasContiguousCoverage(EquatableArray<FieldModel> fields, Func<FieldModel, bool> predicate, out int totalLength)
  {
    totalLength = 0;
    List<(int Offset, int Size)>? ranges = null;
    for (var i = 0; i < fields.Count; i++)
    {
      var field = fields[i];
      if (!predicate(field))
      {
        continue;
      }

      if (field.Size.Kind != SizeKind.Known || field.Size.Bytes <= 0)
      {
        return false;
      }

      (ranges ??= new List<(int Offset, int Size)>()).Add((field.Offset, field.Size.Bytes));
    }

    if (ranges is null)
    {
      return false;
    }

    ranges.Sort(static (left, right) => left.Offset.CompareTo(right.Offset));
    var expected = 0;
    foreach (var (offset, size) in ranges)
    {
      if (offset != expected)
      {
        return false;
      }

      expected += size;
    }

    totalLength = expected;
    return true;
  }

  /// <summary>构造函数中的读取语句；<see langword="null" /> 表示不发射。</summary>
  public static string? ConstructorStatement(FieldModel field, int index)
  {
    if (!IsEmittable(field) || !field.CanWriteInConstructor)
    {
      return null;
    }

    var target = Target(field);
    var slice = $"data.Slice({field.Offset}, {SizeExpr(field)})";

    if (!IsTypeSized(field))
    {
      return $"{target} = {slice}.ToT<{field.TypeName}>(mode);";
    }

    // 没有实例 ReadFromBytes 的类型改走构造器，避免落到泛型扩展整块变换。
    if (field.Access == TypeSizedAccess.Constructor)
    {
      return $"{target} = new {field.TypeName}({slice}, mode);";
    }

    if (field.IsReadonly || field.Kind == FieldKind.Property)
    {
      var temp = $"__tmp{index}";
      return $"var {temp} = default({field.TypeName}); {temp}.ReadFromBytes({slice}, mode); {target} = {temp};";
    }

    return $"{target} = default; {target}.ReadFromBytes({slice}, mode);";
  }

  /// <summary><c>WriteTo</c> 中的写出语句；<see langword="null" /> 表示不发射。</summary>
  /// <remarks>自定义 struct 统一走实例 <c>WriteTo</c>：有实例方法的类型按字段写出，其余绑定到泛型扩展整块写出（SBBIT0016 提示）。</remarks>
  public static string? WriteStatement(FieldModel field)
  {
    if (!IsEmittable(field))
    {
      return null;
    }

    var target = Target(field);
    var slice = $"span.Slice({field.Offset}, {SizeExpr(field)})";

    return IsTypeSized(field)
      ? $"{target}.WriteTo({slice}, mode);"
      : $"{target}.WriteTo<{field.TypeName}>({slice}, mode);";
  }

  /// <summary><c>ReadFromBytes</c> 中的读入语句；<see langword="null" /> 表示不发射。</summary>
  public static string? ReadStatement(FieldModel field, int index)
  {
    if (!IsEmittable(field) || !field.CanWriteOnRead)
    {
      return null;
    }

    var target = Target(field);
    var slice = $"data.Slice({field.Offset}, {SizeExpr(field)})";

    if (!IsTypeSized(field))
    {
      return $"{target} = {slice}.ToT<{field.TypeName}>(mode);";
    }

    if (field.Access == TypeSizedAccess.Constructor)
    {
      return $"{target} = new {field.TypeName}({slice}, mode);";
    }

    if (field.Kind == FieldKind.Property)
    {
      var temp = $"__tmp{index}";
      return $"var {temp} = default({field.TypeName}); {temp}.ReadFromBytes({slice}, mode); {target} = {temp};";
    }

    return $"{target}.ReadFromBytes({slice}, mode);";
  }
}
