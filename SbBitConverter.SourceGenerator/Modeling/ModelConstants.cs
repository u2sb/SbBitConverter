namespace SbBitConverter.SourceGenerator.Modeling;

/// <summary>模型层常量。</summary>
/// <remarks><c>Modeling</c> 下的模型类型刻意不引用 Microsoft.CodeAnalysis，以便 <c>Emitting</c> 层在不依赖 Roslyn 的前提下消费（可用纯数据单测）。</remarks>
internal static class ModelConstants
{
  /// <summary>尺寸依赖目标平台指针宽度时的占位值。</summary>
  /// <remarks>该值仅用于 <see cref="SizeState" /> 的兼容映射；建模层用 <see cref="SizeState.Pointer" /> 三态，发射层用 <c>Unsafe.SizeOf&lt;nint&gt;()</c>，不把宿主位数烘焙进产物。</remarks>
  public const int PointerSizePlaceholder = -1;
}
