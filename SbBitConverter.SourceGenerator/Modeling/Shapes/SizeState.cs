namespace SbBitConverter.SourceGenerator.Modeling;

/// <summary>尺寸的“可解析性”三态。</summary>
internal enum SizeKind : byte
{
  /// <summary>编译期已知字节数。</summary>
  Known = 0,

  /// <summary>编译期只能知道“如何求值”（指针宽度 / <c>Unsafe.SizeOf&lt;T&gt;()</c>），值在运行期才确定。</summary>
  RuntimeDetermined = 1,

  /// <summary>该类型根本无法参与定长布局（非 unmanaged / 指针 / ref struct 等）。</summary>
  Unsupported = 2
}

/// <summary>运行期尺寸的来源通道。</summary>
internal enum SizeChannel : byte
{
  None = 0,
  PlatformPointer = 1,
  UnsafeSizeOf = 2
}

/// <summary>尺寸的来源与可解析性，取代 <c>0</c>、<c>-1</c>、<c>int.MinValue</c> 三个魔法值。</summary>
/// <remarks>
/// 对应关系：<c>0</c> 为自定义 struct 用 <c>Unsafe.SizeOf&lt;T&gt;()</c>、<c>-1</c> 为指针宽度占位、<c>int.MinValue</c> 为非 unmanaged；该类型只含值类型成员，可安全参与增量缓存键。
/// </remarks>
internal readonly record struct SizeState(SizeKind Kind, int Bytes, SizeChannel Channel, string? Reason)
{
  /// <summary>编译期已知的字节数。</summary>
  public static SizeState Known(int bytes) => new(SizeKind.Known, bytes, SizeChannel.None, null);

  /// <summary>指针宽度（<c>IntPtr</c>/<c>UIntPtr</c>）：由运行期平台决定。</summary>
  public static SizeState Pointer() => new(SizeKind.RuntimeDetermined, 0, SizeChannel.PlatformPointer, null);

  /// <summary>自定义 unmanaged struct：由 <c>Unsafe.SizeOf&lt;T&gt;()</c> 在运行期求值。</summary>
  public static SizeState TypeSize() => new(SizeKind.RuntimeDetermined, 0, SizeChannel.UnsafeSizeOf, null);

  /// <summary>不可用于定长布局。</summary>
  public static SizeState Rejected(string reason) => new(SizeKind.Unsupported, 0, SizeChannel.None, reason);

  /// <summary>是否可用（<see cref="SizeKind.Unsupported" /> 之外都可用）。</summary>
  public bool IsUsable => Kind != SizeKind.Unsupported;

  /// <summary>尺寸是否只能在运行期求值。</summary>
  public bool IsRuntimeDetermined => Kind == SizeKind.RuntimeDetermined;

  /// <summary>
  ///   结构体字段发射是否支持：<c>1/2/4/8</c> 走 <c>ToT&lt;T&gt;</c>；
  ///   运行期尺寸走 <c>Unsafe.SizeOf&lt;T&gt;()</c>；<c>16</c> 等尺寸仍按原行为跳过。
  /// </summary>
  public bool IsStructFieldEmittable
    => Kind == SizeKind.RuntimeDetermined || (Kind == SizeKind.Known && Bytes is 1 or 2 or 4 or 8);

  /// <summary>编译期可判定的字节数；<see cref="SizeKind.RuntimeDetermined" /> 且非指针时返回 -1。</summary>
  public int Resolve(int pointerSize) => Kind switch
  {
    SizeKind.Known => Bytes,
    SizeKind.RuntimeDetermined when Channel == SizeChannel.PlatformPointer => pointerSize,
    _ => -1
  };

  /// <summary>把重构前的魔法值映射到三态（测试与旧调用点便利）。</summary>
  public static implicit operator SizeState(int legacy) => legacy switch
  {
    0 => TypeSize(),
    ModelConstants.PointerSizePlaceholder => Pointer(),
    int.MinValue => Rejected("类型不是 unmanaged 值类型"),
    _ => Known(legacy)
  };
}
