using System;
using System.Runtime.CompilerServices;

#pragma warning disable IDE0130
namespace Sb.Extensions.System;

/// <summary><see cref="BitSpan" /> / <see cref="ReadOnlyBitSpan" /> / <see cref="BitMemory" /> 共用的内部异常帮助。</summary>
/// <remarks>所有 <see cref="ArgumentOutOfRangeException" /> 使用 (paramName, actualValue, message) 形式，<c>ParamName</c> 必须是真实参数名。</remarks>
internal static class BitSpanException
{
  /// <summary>
  ///   视图底层缓冲区允许的最大字节数：<c>buffer.Length * 8</c> 必须落在 <see cref="int" /> 内。
  /// </summary>
  internal const int MaxBufferLength = int.MaxValue / 8;

  /// <summary>缓冲区过大时抛出 <see cref="ArgumentOutOfRangeException" />。</summary>
  /// <param name="paramName">真实参数名。</param>
  /// <param name="bufferLength">缓冲区字节长度。</param>
  [MethodImpl(MethodImplOptions.NoInlining)]
  internal static void ThrowBufferTooLarge(string paramName, int bufferLength)
  {
    if (bufferLength > MaxBufferLength)
    {
      throw new ArgumentOutOfRangeException(paramName, bufferLength,
        $"Buffer is too large: bit length must fit in Int32 (max {MaxBufferLength} bytes / {MaxBufferLength * 8} bits).");
    }
  }

  /// <summary>位长参数非法（负数）时抛出。</summary>
  [MethodImpl(MethodImplOptions.NoInlining)]
  internal static void ThrowInvalidBitCount(string paramName, int bitCount, long maxBits)
  {
    throw new ArgumentOutOfRangeException(paramName, bitCount,
      $"Bit count must be non-negative (max available bits: {maxBits}).");
  }

  /// <summary>起始位偏移非法（不在 [0, 8)）时抛出。</summary>
  [MethodImpl(MethodImplOptions.NoInlining)]
  internal static void ThrowInvalidStartBitOffset(string paramName, int startBitOffset)
  {
    throw new ArgumentOutOfRangeException(paramName, startBitOffset, "startBitOffset must be in [0, 8).");
  }

  /// <summary>切片 / 范围参数越界时抛出；<paramref name="paramName" /> 指向实际越界的参数。</summary>
  [MethodImpl(MethodImplOptions.NoInlining)]
  internal static void ThrowInvalidSlice(string paramName, int value, int start, int length, int viewLength)
  {
    throw new ArgumentOutOfRangeException(paramName, value,
      $"Invalid slice arguments: start={start}, length={length}, Length={viewLength}.");
  }

  /// <summary>按位索引越界时抛出。</summary>
  [MethodImpl(MethodImplOptions.NoInlining)]
  internal static void ThrowIndexOutOfRange(int index, int length)
  {
    throw new ArgumentOutOfRangeException(nameof(index), index, $"Index out of range. Length={length}");
  }

  /// <summary>两个视图位长不等时抛出。</summary>
  [MethodImpl(MethodImplOptions.NoInlining)]
  internal static void ThrowLengthMismatch(int length, int otherLength)
  {
    throw new ArgumentException($"Bit length mismatch: {length} != {otherLength}.", "other");
  }

  /// <summary>缓冲区不足以容纳声明的位长 / 偏移时抛出。</summary>
  [MethodImpl(MethodImplOptions.NoInlining)]
  internal static void ThrowInsufficientBuffer(long requiredBytes, int bufferLength)
  {
    throw new ArgumentException(
      $"Insufficient buffer: {requiredBytes} byte(s) required, but buffer length is {bufferLength}.",
      "buffer");
  }

  /// <summary>目标缓冲区可用位数不足时抛出。</summary>
  [MethodImpl(MethodImplOptions.NoInlining)]
  internal static void ThrowDestinationTooShort(long destinationBits, int requiredBits)
  {
    throw new ArgumentException(
      $"Destination span is too short: {destinationBits} bit(s) available, {requiredBits} bit(s) required.",
      "destination");
  }

  /// <summary>源缓冲区可用位数不足时抛出。</summary>
  [MethodImpl(MethodImplOptions.NoInlining)]
  internal static void ThrowSourceTooShort(long sourceBits, int requiredBits)
  {
    throw new ArgumentException(
      $"Source span is too short: {sourceBits} bit(s) available, {requiredBits} bit(s) required.",
      "source");
  }

  /// <summary><c>GetT</c> 的字段位长超出类型容量时抛出。</summary>
  [MethodImpl(MethodImplOptions.NoInlining)]
  internal static void ThrowInvalidFieldLength(string paramName, int length, int maxBits)
  {
    throw new ArgumentOutOfRangeException(paramName, length, $"Field length must be in [1, {maxBits}].");
  }

  /// <summary><c>GetT</c> 的类型超过 8 字节时抛出，更大类型应使用 <see cref="BitSpan.CopyBits" />。</summary>
  [MethodImpl(MethodImplOptions.NoInlining)]
  internal static void ThrowUnsupportedValueType<T>()
  {
    throw new NotSupportedException(
      $"GetT<{typeof(T).Name}>() only supports unmanaged types with Unsafe.SizeOf<T>() <= 8 "
      + "(primitives such as byte/sbyte/short/ushort/int/uint/long/ulong/float/double). "
      + "For larger types use CopyBits to a caller-provided buffer.");
  }
}
