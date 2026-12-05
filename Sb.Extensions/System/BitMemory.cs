using System;
using System.Buffers;
using System.Collections;
using System.Runtime.CompilerServices;

#pragma warning disable IDE0130
namespace Sb.Extensions.System;

/// <summary>可写位视图（<c>Memory&lt;byte&gt;</c> 版）：不拥有缓冲区，零拷贝把字节解释为位序列，可存入字段并跨 <c>await</c> 保存。</summary>
/// <remarks>位索引固定为 LSB0，与 <see cref="BitSpan" /> 一致；视图操作零分配，显式分配只发生在 <see cref="ToBitArray" /> / <see cref="ToBoolArray" />。</remarks>
public readonly struct BitMemory : IEquatable<BitMemory>
{
  private readonly Memory<byte> _memory;
  private readonly int _startBitOffset;

  /// <summary>使用字节内存构造位视图，位长为内存总位数、起始位偏移为 0。</summary>
  /// <param name="memory">底层字节内存；视图不复制、不拥有它。</param>
  /// <exception cref="ArgumentOutOfRangeException">内存过大，位长溢出 <see cref="int" />。</exception>
  public BitMemory(Memory<byte> memory)
  {
    BitSpanException.ThrowBufferTooLarge(nameof(memory), memory.Length);
    _memory = memory;
    Length = memory.Length * 8;
    _startBitOffset = 0;
  }

  /// <summary>使用字节内存、位长与起始位偏移构造位视图。</summary>
  /// <param name="memory">底层字节内存；视图不复制、不拥有它。</param>
  /// <param name="bitCount">位长（<c>&gt;= 0</c>）；偏移与位长须落在内存内。</param>
  /// <param name="startBitOffset">视图起点相对内存首字节的位偏移（0–7）。</param>
  /// <exception cref="ArgumentOutOfRangeException"><paramref name="bitCount" /> 为负数、<paramref name="startBitOffset" /> 不在 [0, 8) 内，或内存过大。</exception>
  /// <exception cref="ArgumentException">内存不足以容纳声明的偏移与位长。</exception>
  public BitMemory(Memory<byte> memory, int bitCount, int startBitOffset = 0)
  {
    BitSpanException.ThrowBufferTooLarge(nameof(memory), memory.Length);

    if (bitCount < 0)
    {
      BitSpanException.ThrowInvalidBitCount(nameof(bitCount), bitCount, (long)memory.Length * 8);
    }

    if (startBitOffset is < 0 or >= 8)
    {
      BitSpanException.ThrowInvalidStartBitOffset(nameof(startBitOffset), startBitOffset);
    }

    var requiredBytes = (startBitOffset + (long)bitCount + 7) >> 3;
    if (requiredBytes > memory.Length)
    {
      BitSpanException.ThrowInsufficientBuffer(requiredBytes, memory.Length);
    }

    _memory = memory.Slice(0, (int)requiredBytes);
    Length = bitCount;
    _startBitOffset = startBitOffset;
  }

  /// <summary>视图的位长。</summary>
  public int Length { get; }

  /// <summary>视图起点相对底层字节段首字节的位偏移（0–7）。</summary>
  public int StartBitOffset => _startBitOffset;

  /// <summary>视图覆盖的字节数：<c>(StartBitOffset + Length + 7) &gt;&gt; 3</c>。</summary>
  public int ByteLength => (_startBitOffset + Length + 7) >> 3;

  /// <summary>是否为空视图（<see cref="Length" /> == 0）。</summary>
  public bool IsEmpty => Length == 0;

  /// <summary>视图覆盖的底层字节内存（<see cref="ByteLength" /> 个字节）。</summary>
  public Memory<byte> Memory => _memory;

  /// <summary>视图覆盖的底层字节 Span（<see cref="ByteLength" /> 个字节）。</summary>
  public Span<byte> Span => _memory.Span;

  /// <summary>把当前视图转换为可写 <see cref="BitSpan" />（零拷贝；Span 生命周期需由调用方保证）。</summary>
  public BitSpan BitSpan => new(_memory.Span, Length, _startBitOffset);

  /// <summary>获取或设置指定位（LSB0）。</summary>
  /// <param name="index">相对视图起点的位索引。</param>
  /// <returns>指定位的值。</returns>
  /// <exception cref="ArgumentOutOfRangeException"><paramref name="index" /> 不在 [0, <see cref="Length" />) 内。</exception>
  public bool this[int index]
  {
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    get => Get(index);
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    set => Set(index, value);
  }

  /// <summary>获取指定位（LSB0）。</summary>
  /// <param name="index">相对视图起点的位索引。</param>
  /// <returns>指定位的值。</returns>
  /// <exception cref="ArgumentOutOfRangeException"><paramref name="index" /> 不在 [0, <see cref="Length" />) 内。</exception>
  [MethodImpl(MethodImplOptions.AggressiveInlining)]
  public bool Get(int index)
  {
    BitOps.ValidateIndex(index, Length);
    return BitOps.Get(_memory.Span, _startBitOffset, index);
  }

  /// <summary>设置指定位（LSB0），只修改该位。</summary>
  /// <param name="index">相对视图起点的位索引。</param>
  /// <param name="value">要写入的位值。</param>
  /// <exception cref="ArgumentOutOfRangeException"><paramref name="index" /> 不在 [0, <see cref="Length" />) 内。</exception>
  [MethodImpl(MethodImplOptions.AggressiveInlining)]
  public void Set(int index, bool value)
  {
    BitOps.ValidateIndex(index, Length);
    BitOps.Set(_memory.Span, _startBitOffset, index, value);
  }

  /// <summary>把视图内 [0, <see cref="Length" />) 位全部置为 <paramref name="value" />；视图外位保持不变。</summary>
  /// <param name="value">要写入的位值。</param>
  public void SetAll(bool value) => BitOps.SetAll(_memory.Span, _startBitOffset, Length, value);

  /// <summary>切片：返回从 <paramref name="start" /> 起、长 <paramref name="length" /> 的新位视图（零拷贝、可链式）。</summary>
  /// <param name="start">相对当前视图起点的起始位。</param>
  /// <param name="length">新视图的位长。</param>
  /// <returns>共享同一底层内存的新位视图。</returns>
  /// <exception cref="ArgumentOutOfRangeException"><paramref name="start" /> 或 <paramref name="length" /> 超出当前视图范围。</exception>
  [MethodImpl(MethodImplOptions.AggressiveInlining)]
  public BitMemory Slice(int start, int length)
  {
    BitOps.ValidateRange(start, length, Length, nameof(start), nameof(length));

    var absoluteBit = _startBitOffset + start;
    var startByte = absoluteBit >> 3;
    var newStartBitOffset = absoluteBit & 7;
    var requiredBytes = (newStartBitOffset + (long)length + 7) >> 3;

    return new BitMemory(_memory.Slice(startByte, (int)requiredBytes), length, newStartBitOffset);
  }

  /// <summary>把视图内 [bitOffset, bitOffset+bitCount) 位按 LSB0 打包写入目标缓冲区前段。</summary>
  /// <param name="destination">目标字节缓冲区；只覆盖其 [0, bitCount) 位，其余位保持不变。</param>
  /// <param name="bitOffset">源视图内的起始位偏移。</param>
  /// <param name="bitCount">要拷贝的位数。</param>
  /// <exception cref="ArgumentOutOfRangeException"><paramref name="bitOffset" /> 或 <paramref name="bitCount" /> 超出视图范围。</exception>
  /// <exception cref="ArgumentException"><paramref name="destination" /> 的位数不足 <paramref name="bitCount" />（ParamName=destination）。</exception>
  public void CopyBits(Span<byte> destination, int bitOffset, int bitCount)
  {
    BitOps.ValidateRange(bitOffset, bitCount, Length, nameof(bitOffset), nameof(bitCount));

    if ((long)destination.Length * 8 < bitCount)
    {
      BitSpanException.ThrowDestinationTooShort((long)destination.Length * 8, bitCount);
    }

    BitOps.CopyBits(_memory.Span, _startBitOffset, bitOffset, bitCount, destination);
  }

  /// <summary>把源缓冲区前段位按 LSB0 解包写入视图内 [bitOffset, bitOffset+bitCount)。</summary>
  /// <param name="source">按 LSB0 打包的源字节缓冲区。</param>
  /// <param name="bitOffset">视图内的目标起始位偏移。</param>
  /// <param name="bitCount">要写入的位数；视图其余位保持不变。</param>
  /// <exception cref="ArgumentOutOfRangeException"><paramref name="bitOffset" /> 或 <paramref name="bitCount" /> 超出视图范围。</exception>
  /// <exception cref="ArgumentException"><paramref name="source" /> 的位数不足 <paramref name="bitCount" />（ParamName=source）。</exception>
  public void WriteBits(ReadOnlySpan<byte> source, int bitOffset, int bitCount)
  {
    BitOps.ValidateRange(bitOffset, bitCount, Length, nameof(bitOffset), nameof(bitCount));

    if ((long)source.Length * 8 < bitCount)
    {
      BitSpanException.ThrowSourceTooShort((long)source.Length * 8, bitCount);
    }

    BitOps.WriteBits(source, _memory.Span, _startBitOffset, bitOffset, bitCount);
  }

  /// <summary>按位取反视图内 [0, <see cref="Length" />) 位；视图外位保持不变。</summary>
  public void Not() => BitOps.Not(_memory.Span, _startBitOffset, Length);

  /// <summary>与另一个等长位视图逐位与（结果写回当前视图）。</summary>
  /// <param name="other">右侧视图。</param>
  /// <exception cref="ArgumentException">两个视图位长不相等。</exception>
  public void And(ReadOnlyBitSpan other)
  {
    EnsureSameLength(other.Length);
    BitOps.Combine(_memory.Span, _startBitOffset, other.Span, other.StartBitOffset, Length, BitwiseOperation.And);
  }

  /// <summary>与另一个等长位视图逐位或（结果写回当前视图）。</summary>
  /// <param name="other">右侧视图。</param>
  /// <exception cref="ArgumentException">两个视图位长不相等。</exception>
  public void Or(ReadOnlyBitSpan other)
  {
    EnsureSameLength(other.Length);
    BitOps.Combine(_memory.Span, _startBitOffset, other.Span, other.StartBitOffset, Length, BitwiseOperation.Or);
  }

  /// <summary>与另一个等长位视图逐位异或（结果写回当前视图）。</summary>
  /// <param name="other">右侧视图。</param>
  /// <exception cref="ArgumentException">两个视图位长不相等。</exception>
  public void Xor(ReadOnlyBitSpan other)
  {
    EnsureSameLength(other.Length);
    BitOps.Combine(_memory.Span, _startBitOffset, other.Span, other.StartBitOffset, Length, BitwiseOperation.Xor);
  }

  /// <summary>读取一个字节值（字段位按 <paramref name="order" /> 组装）。</summary>
  /// <param name="offset">相对视图起点的字段起始位。</param>
  /// <param name="length">字段位长（默认 8）。</param>
  /// <param name="order">位序（默认 <see cref="BitOrder.Lsb0" />）。</param>
  public byte GetByte(int offset, int length = 8, BitOrder order = BitOrder.Lsb0)
    => GetT<byte>(offset, length, order);

  /// <summary>读取一个 <see cref="ushort" /> 值（字段位按 <paramref name="order" /> 组装）。</summary>
  /// <param name="offset">相对视图起点的字段起始位。</param>
  /// <param name="length">字段位长（默认 16）。</param>
  /// <param name="order">位序（默认 <see cref="BitOrder.Lsb0" />）。</param>
  public ushort GetUInt16(int offset, int length = 16, BitOrder order = BitOrder.Lsb0)
    => GetT<ushort>(offset, length, order);

  /// <summary>读取一个 <see cref="uint" /> 值（字段位按 <paramref name="order" /> 组装）。</summary>
  /// <param name="offset">相对视图起点的字段起始位。</param>
  /// <param name="length">字段位长（默认 32）。</param>
  /// <param name="order">位序（默认 <see cref="BitOrder.Lsb0" />）。</param>
  public uint GetUInt32(int offset, int length = 32, BitOrder order = BitOrder.Lsb0)
    => GetT<uint>(offset, length, order);

  /// <summary>读取一个 <see cref="ulong" /> 值（字段位按 <paramref name="order" /> 组装）。</summary>
  /// <param name="offset">相对视图起点的字段起始位。</param>
  /// <param name="length">字段位长（默认 64）。</param>
  /// <param name="order">位序（默认 <see cref="BitOrder.Lsb0" />）。</param>
  public ulong GetUInt64(int offset, int length = 64, BitOrder order = BitOrder.Lsb0)
    => GetT<ulong>(offset, length, order);

  /// <summary>把视图内 [offset, offset+length) 位组装为 <c>T</c> 值（≤8 字节 unmanaged 类型）。</summary>
  /// <param name="offset">字段起始位。</param>
  /// <param name="length">字段位长，须在 [1, sizeof(T)*8] 内。</param>
  /// <param name="order">位序，默认 <see cref="BitOrder.Lsb0" />。</param>
  /// <remarks>更大类型请用 <see cref="CopyBits" />。</remarks>
  /// <exception cref="ArgumentOutOfRangeException"><paramref name="length" /> 不在 [1, sizeof(T)*8] 内，或字段范围超出视图。</exception>
  /// <exception cref="NotSupportedException"><c>Unsafe.SizeOf&lt;T&gt;()</c> 大于 8。</exception>
  public T GetT<T>(int offset, int length, BitOrder order = BitOrder.Lsb0) where T : unmanaged
    => BitOps.ReadValue<T>(_memory.Span, _startBitOffset, Length, offset, length, order);

  /// <summary>转换为 <see cref="BitArray" />（显式分配；位长精确等于 <see cref="Length" />）。</summary>
  /// <returns>位长等于 <see cref="Length" /> 的位数组。</returns>
  public BitArray ToBitArray()
  {
    var result = new BitArray(Length);
    for (var i = 0; i < Length; i++)
    {
      if (Get(i))
      {
        result[i] = true;
      }
    }

    return result;
  }

  /// <summary>转换为 <see cref="bool" /> 数组（显式分配；长度等于 <see cref="Length" />）。</summary>
  /// <returns>逐位值组成的 <see cref="bool" /> 数组。</returns>
  public bool[] ToBoolArray()
  {
    var result = new bool[Length];
    for (var i = 0; i < Length; i++)
    {
      result[i] = Get(i);
    }

    return result;
  }

  /// <summary>固定底层内存，返回 <see cref="MemoryHandle" />（用后必须 Dispose）。</summary>
  /// <returns>内存句柄。</returns>
  public MemoryHandle Pin() => _memory.Pin();

  /// <summary>按位内容比较两个视图：长度相同且逐位相等，不比较底层内存身份。</summary>
  /// <param name="other">另一个位视图。</param>
  /// <returns>内容相等返回 <see langword="true" />。</returns>
  public bool Equals(BitMemory other)
    => Length == other.Length
       && BitOps.ContentEquals(_memory.Span, _startBitOffset, other._memory.Span, other._startBitOffset, Length);

  /// <summary>比较存储：底层内存身份 + 起始位偏移 + 位长，用于判断是否同一视图。</summary>
  /// <param name="other">另一个位视图。</param>
  /// <returns>存储与范围完全一致时返回 <see langword="true" />。</returns>
  public bool EqualsStorage(in BitMemory other)
    => _memory.Equals(other._memory)
       && _startBitOffset == other._startBitOffset
       && Length == other.Length;

  /// <inheritdoc />
  public override bool Equals(object? obj) => obj is BitMemory other && Equals(other);

  /// <inheritdoc />
  public override int GetHashCode() => BitOps.ContentHashCode(_memory.Span, _startBitOffset, Length);

  /// <summary>按位内容比较两个视图是否相等。</summary>
  /// <param name="left">左侧视图。</param>
  /// <param name="right">右侧视图。</param>
  /// <returns>内容相等返回 <see langword="true" />。</returns>
  public static bool operator ==(BitMemory left, BitMemory right) => left.Equals(right);

  /// <summary>按位内容比较两个视图是否不等。</summary>
  /// <param name="left">左侧视图。</param>
  /// <param name="right">右侧视图。</param>
  /// <returns>内容不等返回 <see langword="true" />。</returns>
  public static bool operator !=(BitMemory left, BitMemory right) => !left.Equals(right);

  [MethodImpl(MethodImplOptions.AggressiveInlining)]
  private void EnsureSameLength(int otherLength)
  {
    if (otherLength != Length)
    {
      BitSpanException.ThrowLengthMismatch(Length, otherLength);
    }
  }
}
