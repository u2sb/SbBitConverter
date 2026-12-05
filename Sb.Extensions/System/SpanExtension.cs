using System;
using System.Runtime.CompilerServices;

#if !NETSTANDARD2_0
using System.Runtime.InteropServices;
#endif

#pragma warning disable IDE0130
namespace Sb.Extensions.System;

/// <summary>
///   把单个 unmanaged 值按连续内存解释为 <see cref="Span{T}" /> / <see cref="ReadOnlySpan{T}" /> 的辅助方法。
/// </summary>
/// <remarks>
///   生成的视图与原值共享存储，写入会直接反映到原值上；长度默认 1（恰好覆盖一个值）。
///   生成代码（定长容器读写）与转换核心都依赖这里，是 netstandard2.0 下 <c>MemoryMarshal.CreateSpan</c> 不可用时的唯一路径。
/// </remarks>
public static class SpanExtension
{
  /// <summary>把一个 unmanaged 值解释为覆盖其全部字节的 <see cref="Span{T}" />。</summary>
  /// <typeparam name="T">值类型，须为 unmanaged。</typeparam>
  /// <param name="source">源值，写入视图等价于写入该值。</param>
  /// <param name="length">视图元素数，默认 1；须非负。</param>
  /// <returns>共享原值存储的视图。</returns>
  /// <exception cref="ArgumentOutOfRangeException"><paramref name="length" /> 为负（仅 netstandard2.0 路径校验）。</exception>
  [MethodImpl(MethodImplOptions.AggressiveInlining)]
  public static Span<T> CreateSpan<T>(scoped ref T source, int length = 1) where T : unmanaged
  {
#if NETSTANDARD2_0
    if (length < 0)
      throw new ArgumentOutOfRangeException(nameof(length));
    unsafe
    {
      return new Span<T>(Unsafe.AsPointer(ref source), length);
    }
#else
    return MemoryMarshal.CreateSpan(ref source, length);
#endif
  }

  /// <summary>把一个 unmanaged 值解释为覆盖其全部字节的只读视图。</summary>
  /// <typeparam name="T">值类型，须为 unmanaged。</typeparam>
  /// <param name="source">源值。</param>
  /// <param name="length">视图元素数，默认 1；须非负。</param>
  /// <returns>共享原值存储的只读视图。</returns>
  /// <exception cref="ArgumentOutOfRangeException"><paramref name="length" /> 为负（仅 netstandard2.0 路径校验）。</exception>
  [MethodImpl(MethodImplOptions.AggressiveInlining)]
  public static ReadOnlySpan<T> CreateReadOnlySpan<T>(scoped in T source, int length = 1) where T : unmanaged
  {
#if NETSTANDARD2_0
    if (length < 0)
      throw new ArgumentOutOfRangeException(nameof(length));
    unsafe
    {
      return new ReadOnlySpan<T>(Unsafe.AsPointer(ref Unsafe.AsRef(in source)), length);
    }
#else
    return MemoryMarshal.CreateReadOnlySpan(ref Unsafe.AsRef(in source), length);
#endif
  }
}
