using SbBitConverter.SourceGenerator.Modeling;

namespace SbBitConverter.SourceGenerator.Emitting;

/// <summary>把建模期留下的指针宽度占位值解析为实际尺寸。</summary>
/// <remarks>该类型与整个 <c>Emitting</c> 层不引用 Microsoft.CodeAnalysis。</remarks>
internal static class SizeResolver
{
  /// <summary>占位值返回 <paramref name="pointerSize" />，其余值原样返回。</summary>
  public static int Resolve(int size, int pointerSize)
    => size == ModelConstants.PointerSizePlaceholder ? pointerSize : size;
}
