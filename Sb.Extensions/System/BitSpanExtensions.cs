using System;
using System.Runtime.CompilerServices;

#pragma warning disable IDE0130
namespace Sb.Extensions.System;

/// <summary>把 <c>Span&lt;byte&gt;</c> / <c>ReadOnlySpan&lt;byte&gt;</c> / <c>Memory&lt;byte&gt;</c> 零拷贝解释为位视图的扩展方法。</summary>
/// <remarks>所有重载都不复制缓冲区：视图与底层存储共享同一块内存。</remarks>
public static class BitSpanExtensions
{
  /// <summary>把整个字节 Span 解释为可写位视图（位长 = <c>buffer.Length * 8</c>）。</summary>
  /// <param name="buffer">字节缓冲区。</param>
  /// <returns>覆盖整个缓冲区的位视图。</returns>
  [MethodImpl(MethodImplOptions.AggressiveInlining)]
  public static BitSpan AsBitSpan(this Span<byte> buffer) => new(buffer);

  /// <summary>把字节 Span 的前 <paramref name="bitCount" /> 位解释为可写位视图。</summary>
  /// <param name="buffer">字节缓冲区。</param>
  /// <param name="bitCount">位长。</param>
  /// <param name="startBitOffset">视图起点相对缓冲区首字节的位偏移（0–7）。</param>
  [MethodImpl(MethodImplOptions.AggressiveInlining)]
  public static BitSpan AsBitSpan(this Span<byte> buffer, int bitCount, int startBitOffset = 0)
    => new(buffer, bitCount, startBitOffset);

  /// <summary>把整个只读字节 Span 解释为只读位视图（位长 = <c>buffer.Length * 8</c>）。</summary>
  /// <param name="buffer">只读字节缓冲区。</param>
  /// <returns>覆盖整个缓冲区的只读位视图。</returns>
  [MethodImpl(MethodImplOptions.AggressiveInlining)]
  public static ReadOnlyBitSpan AsBitSpan(this ReadOnlySpan<byte> buffer) => new(buffer);

  /// <summary>把只读字节 Span 的前 <paramref name="bitCount" /> 位解释为只读位视图。</summary>
  /// <param name="buffer">只读字节缓冲区。</param>
  /// <param name="bitCount">位长。</param>
  /// <param name="startBitOffset">视图起点相对缓冲区首字节的位偏移（0–7）。</param>
  [MethodImpl(MethodImplOptions.AggressiveInlining)]
  public static ReadOnlyBitSpan AsBitSpan(this ReadOnlySpan<byte> buffer, int bitCount, int startBitOffset = 0)
    => new(buffer, bitCount, startBitOffset);

  /// <summary>把 <c>Memory&lt;byte&gt;</c> 解释为覆盖整个内存的可写位视图。</summary>
  /// <remarks>返回的是 ref struct 视图，底层存储必须在使用期间保持有效；需跨 <c>await</c> 保存时请用 <see cref="AsBitMemory" />。</remarks>
  [MethodImpl(MethodImplOptions.AggressiveInlining)]
  public static BitSpan AsBitSpan(this Memory<byte> memory) => new(memory.Span);

  /// <summary>把只读 <c>Memory&lt;byte&gt;</c> 解释为覆盖整个内存的只读位视图。</summary>
  /// <remarks>返回的是 ref struct 视图：底层存储必须在使用期间保持有效。</remarks>
  [MethodImpl(MethodImplOptions.AggressiveInlining)]
  public static ReadOnlyBitSpan AsBitSpan(this ReadOnlyMemory<byte> memory) => new(memory.Span);

  /// <summary>把 <c>Memory&lt;byte&gt;</c> 解释为可写 <see cref="BitMemory" /> 视图（零拷贝，可跨 <c>await</c>）。</summary>
  /// <param name="memory">字节内存。</param>
  /// <param name="bitCount">位长；传负数表示覆盖整个内存（此时偏移必须为 0）。</param>
  /// <param name="startBitOffset">起点位偏移（0–7）。</param>
  public static BitMemory AsBitMemory(
    this Memory<byte> memory,
    int bitCount = -1,
    int startBitOffset = 0)
  {
    if (bitCount >= 0)
    {
      return new BitMemory(memory, bitCount, startBitOffset);
    }

    if (startBitOffset != 0)
    {
      throw new ArgumentOutOfRangeException(nameof(startBitOffset), startBitOffset,
        "startBitOffset must be 0 when bitCount < 0 (the whole memory is used).");
    }

    return new BitMemory(memory);
  }
}
