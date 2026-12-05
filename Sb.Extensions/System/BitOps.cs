using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

#pragma warning disable IDE0130
namespace Sb.Extensions.System;

/// <summary>按位逻辑运算种类（<see cref="BitOps" /> 内部使用）。</summary>
internal enum BitwiseOperation
{
  /// <summary>按位与。</summary>
  And,

  /// <summary>按位或。</summary>
  Or,

  /// <summary>按位异或。</summary>
  Xor
}

/// <summary>位视图的共享内部实现：边界校验、LSB0 位访问 / 拷贝 / 解包、按位逻辑运算、数值读取。</summary>
/// <remarks>视图由 (storage, startBitOffset, viewLength) 描述，调用方负责范围合法；方法只做 Span 读写与 stackalloc，零分配。</remarks>
internal static class BitOps
{
  /// <summary>取视图内指定索引的位（调用方保证 index 在 [0, viewLength)）。</summary>
  [MethodImpl(MethodImplOptions.AggressiveInlining)]
  internal static bool Get(ReadOnlySpan<byte> storage, int startBitOffset, int index)
  {
    var absoluteBit = startBitOffset + index;
    return (storage[absoluteBit >> 3] & (1 << (absoluteBit & 7))) != 0;
  }

  /// <summary>写视图内指定索引的位（只改目标位，调用方保证 index 在 [0, viewLength)）。</summary>
  [MethodImpl(MethodImplOptions.AggressiveInlining)]
  internal static void Set(Span<byte> storage, int startBitOffset, int index, bool value)
  {
    var absoluteBit = startBitOffset + index;
    ref var target = ref storage[absoluteBit >> 3];
    var mask = (byte)(1 << (absoluteBit & 7));
    if (value)
    {
      target |= mask;
    }
    else
    {
      target &= (byte)~mask;
    }
  }

  /// <summary>把视图的 [0, length) 位全部置为 <paramref name="value" />，视图外位保持不变。</summary>
  internal static void SetAll(Span<byte> storage, int startBitOffset, int length, bool value)
  {
    if (length == 0)
    {
      return;
    }

    var firstBit = startBitOffset;
    var endBit = startBitOffset + length; // exclusive
    var firstByte = firstBit >> 3;
    var lastByte = (endBit - 1) >> 3;

    for (var b = firstByte; b <= lastByte; b++)
    {
      var lo = b == firstByte ? firstBit & 7 : 0;
      var hi = b == lastByte ? ((endBit - 1) & 7) + 1 : 8;
      var mask = (byte)((0xFF >> (8 - (hi - lo))) << lo);
      if (value)
      {
        storage[b] |= mask;
      }
      else
      {
        storage[b] &= (byte)~mask;
      }
    }
  }

  /// <summary>按位取反视图的 [0, length) 位，视图外位保持不变。</summary>
  internal static void Not(Span<byte> storage, int startBitOffset, int length)
  {
    if (length == 0)
    {
      return;
    }

    var firstBit = startBitOffset;
    var endBit = startBitOffset + length; // exclusive
    var firstByte = firstBit >> 3;
    var lastByte = (endBit - 1) >> 3;

    for (var b = firstByte; b <= lastByte; b++)
    {
      var lo = b == firstByte ? firstBit & 7 : 0;
      var hi = b == lastByte ? ((endBit - 1) & 7) + 1 : 8;
      var mask = (byte)((0xFF >> (8 - (hi - lo))) << lo);
      storage[b] ^= mask;
    }
  }

  /// <summary>
  ///   对两个视图逐位做与 / 或 / 异或，结果写回第一个视图；两视图位长必须相等。
  ///   <para>整字节对齐时走字节循环快路径，否则逐位运算。</para>
  /// </summary>
  internal static void Combine(
    Span<byte> storage,
    int startBitOffset,
    ReadOnlySpan<byte> otherStorage,
    int otherStartBitOffset,
    int length,
    BitwiseOperation operation)
  {
    if ((startBitOffset & 7) == 0 && (otherStartBitOffset & 7) == 0 && (length & 7) == 0)
    {
      var byteCount = length >> 3;
      var left = storage.Slice(startBitOffset >> 3, byteCount);
      var right = otherStorage.Slice(otherStartBitOffset >> 3, byteCount);
      for (var i = 0; i < byteCount; i++)
      {
        left[i] = operation switch
        {
          BitwiseOperation.And => (byte)(left[i] & right[i]),
          BitwiseOperation.Or => (byte)(left[i] | right[i]),
          _ => (byte)(left[i] ^ right[i])
        };
      }

      return;
    }

    for (var i = 0; i < length; i++)
    {
      var lhs = Get(storage, startBitOffset, i);
      var rhs = Get(otherStorage, otherStartBitOffset, i);
      Set(storage, startBitOffset, i, operation switch
      {
        BitwiseOperation.And => lhs & rhs,
        BitwiseOperation.Or => lhs | rhs,
        _ => lhs ^ rhs
      });
    }
  }

  /// <summary>
  ///   把源视图从 <paramref name="sourceOffset" /> 起、共 <paramref name="bitCount" /> 位，按 LSB0 打包到
  ///   <paramref name="destination" /> 的 [0, bitCount) 位；目标其余位保持不变。
  /// </summary>
  internal static void CopyBits(
    ReadOnlySpan<byte> storage,
    int startBitOffset,
    int sourceOffset,
    int bitCount,
    Span<byte> destination)
  {
    var absoluteBit = startBitOffset + sourceOffset;

    // 整字节对齐：先按字节拷贝，再逐位处理尾部。
    var fullBytes = (absoluteBit & 7) == 0 ? bitCount >> 3 : 0;
    var sourceByte = absoluteBit >> 3;
    for (var i = 0; i < fullBytes; i++)
    {
      destination[i] = storage[sourceByte + i];
    }

    for (var j = fullBytes << 3; j < bitCount; j++)
    {
      var value = Get(storage, startBitOffset, sourceOffset + j);
      var destinationByte = j >> 3;
      var mask = (byte)(1 << (j & 7));
      destination[destinationByte] = value
        ? (byte)(destination[destinationByte] | mask)
        : (byte)(destination[destinationByte] & (byte)~mask);
    }
  }

  /// <summary>
  ///   把 <paramref name="source" /> 的 [0, bitCount) 位按 LSB0 解包，写入视图从
  ///   <paramref name="destinationOffset" /> 起的位置；视图其余位保持不变。
  /// </summary>
  internal static void WriteBits(
    ReadOnlySpan<byte> source,
    Span<byte> storage,
    int startBitOffset,
    int destinationOffset,
    int bitCount)
  {
    var absoluteBit = startBitOffset + destinationOffset;

    if ((absoluteBit & 7) == 0)
    {
      var fullBytes = bitCount >> 3;
      var destinationByte = absoluteBit >> 3;
      for (var i = 0; i < fullBytes; i++)
      {
        storage[destinationByte + i] = source[i];
      }

      for (var j = fullBytes << 3; j < bitCount; j++)
      {
        var value = (source[j >> 3] & (1 << (j & 7))) != 0;
        Set(storage, startBitOffset, destinationOffset + j, value);
      }

      return;
    }

    for (var j = 0; j < bitCount; j++)
    {
      var value = (source[j >> 3] & (1 << (j & 7))) != 0;
      Set(storage, startBitOffset, destinationOffset + j, value);
    }
  }

  /// <summary>比较两个视图的位内容（长度相同；不比较底层内存身份）。</summary>
  internal static bool ContentEquals(
    ReadOnlySpan<byte> storage,
    int startBitOffset,
    ReadOnlySpan<byte> otherStorage,
    int otherStartBitOffset,
    int length)
  {
    if ((startBitOffset & 7) == 0 && (otherStartBitOffset & 7) == 0 && (length & 7) == 0)
    {
      var byteCount = length >> 3;
      return storage.Slice(startBitOffset >> 3, byteCount)
        .SequenceEqual(otherStorage.Slice(otherStartBitOffset >> 3, byteCount));
    }

    for (var i = 0; i < length; i++)
    {
      if (Get(storage, startBitOffset, i) != Get(otherStorage, otherStartBitOffset, i))
      {
        return false;
      }
    }

    return true;
  }

  /// <summary>按位内容计算哈希码（与 <see cref="ContentEquals" /> 语义一致）。</summary>
  internal static int ContentHashCode(ReadOnlySpan<byte> storage, int startBitOffset, int length)
  {
    unchecked
    {
      var hash = 17;
      for (var i = 0; i < length; i++)
      {
        hash = (hash * 31) + (Get(storage, startBitOffset, i) ? 1 : 0);
      }

      return hash;
    }
  }

  /// <summary>按 <paramref name="order" /> 把视图内 [offset, offset+length) 位组装为 <c>T</c> 值。</summary>
  /// <remarks>Lsb0 时字段第 j 位对应结果第 j 位；Msb0 时对应结果的 length-1-j 位。结果高位零扩展，不依赖宿主字节序。</remarks>
  internal static T ReadValue<T>(
    ReadOnlySpan<byte> storage,
    int startBitOffset,
    int viewLength,
    int offset,
    int length,
    BitOrder order)
    where T : unmanaged
  {
    var size = Unsafe.SizeOf<T>();
    if (size > 8)
    {
      BitSpanException.ThrowUnsupportedValueType<T>();
    }

    if (length < 1 || length > size * 8)
    {
      BitSpanException.ThrowInvalidFieldLength(nameof(length), length, size * 8);
    }

    if ((uint)offset > (uint)viewLength)
    {
      BitSpanException.ThrowInvalidSlice(nameof(offset), offset, offset, length, viewLength);
    }

    if ((uint)length > (uint)(viewLength - offset))
    {
      BitSpanException.ThrowInvalidSlice(nameof(length), length, offset, length, viewLength);
    }

    Span<byte> temp = stackalloc byte[8];
    temp.Clear();

    if (order == BitOrder.Lsb0)
    {
      for (var j = 0; j < length; j++)
      {
        if (Get(storage, startBitOffset, offset + j))
        {
          temp[j >> 3] |= (byte)(1 << (j & 7));
        }
      }
    }
    else
    {
      for (var j = 0; j < length; j++)
      {
        var targetBit = length - 1 - j;
        if (Get(storage, startBitOffset, offset + j))
        {
          temp[targetBit >> 3] |= (byte)(1 << (targetBit & 7));
        }
      }
    }

    // 组装出的 temp 是“数值 bit 的 little-endian 字节布局”；大端宿主需翻转后按原生布局重解释。
    if (!BitConverter.IsLittleEndian)
    {
      temp[..size].Reverse();
    }

    return MemoryMarshal.Read<T>(temp[..size]);
  }

  /// <summary>校验区间 [offset, offset+length) 落在视图 [0, viewLength) 内。</summary>
  [MethodImpl(MethodImplOptions.AggressiveInlining)]
  internal static void ValidateRange(
    int offset,
    int length,
    int viewLength,
    string offsetParamName,
    string lengthParamName)
  {
    if ((uint)offset > (uint)viewLength)
    {
      BitSpanException.ThrowInvalidSlice(offsetParamName, offset, offset, length, viewLength);
    }

    if ((uint)length > (uint)(viewLength - offset))
    {
      BitSpanException.ThrowInvalidSlice(lengthParamName, length, offset, length, viewLength);
    }
  }

  /// <summary>校验按位索引落在 [0, viewLength) 内。</summary>
  [MethodImpl(MethodImplOptions.AggressiveInlining)]
  internal static void ValidateIndex(int index, int viewLength)
  {
    if ((uint)index >= (uint)viewLength)
    {
      BitSpanException.ThrowIndexOutOfRange(index, viewLength);
    }
  }
}
