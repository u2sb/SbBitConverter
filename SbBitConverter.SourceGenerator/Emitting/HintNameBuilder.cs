namespace SbBitConverter.SourceGenerator.Emitting;

/// <summary>
///   生成 hint 名：命名空间与类型名都不含 <c>_</c> 时用 <c>ns + "_" + Type</c>，任一部分含 <c>_</c> 时把该部分的 <c>_</c> 换成 <c>-</c> 并以两个下划线连接。
/// </summary>
/// <remarks>两种形态由“是否含 <c>-</c>”区分（标识符不可能含 <c>-</c>），因此互不相交、整体单射。</remarks>
internal static class HintNameBuilder
{
  /// <summary>构造 hint 名。</summary>
  /// <param name="namespaceName">命名空间显示名（空串表示全局命名空间）。</param>
  /// <param name="typeName">类型名（未转义的原始简单名）。</param>
  /// <param name="suffix">管线后缀，如 <c>_SbBitConverterArray.g.cs</c>。</param>
  public static string Build(string namespaceName, string typeName, string suffix)
  {
    // hint 只是文件名片段：去掉关键字转义用的 '@'（同一命名空间去掉后仍唯一）。
    var hintNamespace = namespaceName.Replace("@", string.Empty);
    var escapedNamespace = hintNamespace.Replace('_', '-');
    var escapedTypeName = typeName.Replace('_', '-');

    var needsEncoding = escapedNamespace != hintNamespace || escapedTypeName != typeName;
    if (!needsEncoding)
    {
      return (hintNamespace.Length == 0 ? string.Empty : hintNamespace + "_") + typeName + suffix;
    }

    return (hintNamespace.Length == 0 ? string.Empty : escapedNamespace + "__") + escapedTypeName + suffix;
  }
}
