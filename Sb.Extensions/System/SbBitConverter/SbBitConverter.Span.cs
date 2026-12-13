using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using CommunityToolkit.HighPerformance;

#pragma warning disable IDE0130
namespace Sb.Extensions.System;

partial class SbBitConverter
{
  /// <summary>校验：BADC/CDAB 按 <c>ushort</c> 单元解释缓冲，长度必须为偶数。</summary>
  /// <remarks>DCBA/ABCD 是整段翻转或恒等，对任意长度都有定义，不走此校验。</remarks>
  private static void EnsureEvenLengthForTwoByteModes(int length)
  {
    if ((length & 1) != 0)
    {
      throw new ArgumentException(
        $"BADC/CDAB interpret the buffer as ushort units and require an even length, actual length {length}; use DCBA/ABCD for arbitrary lengths.",
        nameof(length));
    }
  }

  /// <summary>
  ///   ReadOnlySpan 拓展
  ///   <param name="source"></param>
  /// </summary>
  extension(scoped in ReadOnlySpan<byte> source)
  {
    /// <summary>
    ///   转换为 short 类型
    /// </summary>
    /// <param name="useBigEndianMode">是否使用大端模式</param>
    /// <returns></returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public short ToInt16(bool useBigEndianMode = false)
    {
      return useBigEndianMode
        ? BinaryPrimitives.ReadInt16BigEndian(source)
        : BinaryPrimitives.ReadInt16LittleEndian(source);
    }

    /// <summary>
    ///   转换为 ushort 类型
    /// </summary>
    /// <param name="useBigEndianMode">是否使用大端模式</param>
    /// <returns></returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ushort ToUInt16(bool useBigEndianMode = false)
    {
      return useBigEndianMode
        ? BinaryPrimitives.ReadUInt16BigEndian(source)
        : BinaryPrimitives.ReadUInt16LittleEndian(source);
    }

    /// <summary>
    ///   转换为 int 类型
    /// </summary>
    /// <param name="useBigEndianMode">是否使用大端模式</param>
    /// <returns></returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int ToInt32(bool useBigEndianMode = false)
    {
      return useBigEndianMode
        ? BinaryPrimitives.ReadInt32BigEndian(source)
        : BinaryPrimitives.ReadInt32LittleEndian(source);
    }

    /// <summary>
    ///   转换为 uint 类型
    /// </summary>
    /// <param name="useBigEndianMode">是否使用大端模式</param>
    /// <returns></returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public uint ToUInt32(bool useBigEndianMode = false)
    {
      return useBigEndianMode
        ? BinaryPrimitives.ReadUInt32BigEndian(source)
        : BinaryPrimitives.ReadUInt32LittleEndian(source);
    }

    /// <summary>
    ///   转换为long类型
    /// </summary>
    /// <param name="useBigEndianMode">是否使用大端模式</param>
    /// <returns></returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public long ToInt64(bool useBigEndianMode = false)
    {
      return useBigEndianMode
        ? BinaryPrimitives.ReadInt64BigEndian(source)
        : BinaryPrimitives.ReadInt64LittleEndian(source);
    }

    /// <summary>
    ///   转换为 ulong 类型
    /// </summary>
    /// <param name="useBigEndianMode">是否使用大端模式</param>
    /// <returns></returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ulong ToUInt64(bool useBigEndianMode = false)
    {
      return useBigEndianMode
        ? BinaryPrimitives.ReadUInt64BigEndian(source)
        : BinaryPrimitives.ReadUInt64LittleEndian(source);
    }

    /// <summary>
    ///   转换为 float 类型
    /// </summary>
    /// <param name="useBigEndianMode">是否使用大端模式</param>
    /// <returns></returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float ToSingle(bool useBigEndianMode = false)
    {
#if NET6_0_OR_GREATER
      return useBigEndianMode
        ? BinaryPrimitives.ReadSingleBigEndian(source)
        : BinaryPrimitives.ReadSingleLittleEndian(source);
#else
      return ToT<float>(source, useBigEndianMode);
#endif
    }

    /// <summary>
    ///   转换为 double 类型
    /// </summary>
    /// <param name="useBigEndianMode">是否使用大端模式</param>
    /// <returns></returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public double ToDouble(bool useBigEndianMode = false)
    {
#if NET6_0_OR_GREATER
      return useBigEndianMode
        ? BinaryPrimitives.ReadDoubleBigEndian(source)
        : BinaryPrimitives.ReadDoubleLittleEndian(source);
#else
      return ToT<double>(source, useBigEndianMode);
#endif
    }

    /// <summary>
    ///   转换到T
    /// </summary>
    /// <param name="useBigEndianMode"></param>
    /// <typeparam name="T"></typeparam>
    /// <returns></returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public T ToT<T>(bool useBigEndianMode = false) where T : unmanaged
    {
      return ToT<T>(source, useBigEndianMode ? BigAndSmallEndianEncodingMode.ABCD : BigAndSmallEndianEncodingMode.DCBA);
    }

    /// <summary>
    ///   转换到T
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <param name="mode"></param>
    /// <returns></returns>
    /// <exception cref="ArgumentException"></exception>
    /// <exception cref="ArgumentOutOfRangeException"></exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public T ToT<T>(BigAndSmallEndianEncodingMode mode) where T : unmanaged
    {
      return mode == NativeMode
        ? MemoryMarshal.Read<T>(source)
        : ToTSlow<T>(source, mode);
    }

    /// <summary>
    ///   写入到 T
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <param name="mode"></param>
    /// <param name="destination"></param>
    /// <returns></returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WriteTo<T>(ref T destination, BigAndSmallEndianEncodingMode mode) where T : unmanaged
    {
      destination = MemoryMarshal.Read<T>(source);
      if (mode != NativeMode)
      {
        ApplyEndiannessSlow(AsByteSpan(ref destination), mode);
      }
    }

#if NET8_0_OR_GREATER
    /// <summary>
    ///   转换为 Int128 类型
    /// </summary>
    /// <param name="useBigEndianMode">是否使用大端模式</param>
    /// <returns></returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Int128 ToInt128(bool useBigEndianMode = false)
    {
      return useBigEndianMode
        ? BinaryPrimitives.ReadInt128BigEndian(source)
        : BinaryPrimitives.ReadInt128LittleEndian(source);
    }

    /// <summary>
    ///   转换为 UInt128 类型
    /// </summary>
    /// <param name="useBigEndianMode">是否使用大端模式</param>
    /// <returns></returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public UInt128 ToUInt128(bool useBigEndianMode = false)
    {
      return useBigEndianMode
        ? BinaryPrimitives.ReadUInt128BigEndian(source)
        : BinaryPrimitives.ReadUInt128LittleEndian(source);
    }

#endif
  }

  /// <summary>
  ///   ReadOnlySpan 拓展
  /// </summary>
  /// <param name="source"></param>
  /// <typeparam name="T"></typeparam>
  extension<T>(scoped in ReadOnlySpan<T> source) where T : unmanaged
  {
    /// <summary>
    ///   解释为 Span
    /// </summary>
    /// <remarks>
    ///   ⚠️ 返回的是可写视图：写入会直接改写只读源背后的存储。
    ///   仅在确认底层存储允许写入时使用；对字符串字面量、只读内存映射等调用会导致访问冲突或数据损坏。
    /// </remarks>
    /// <returns></returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Span<T> AsSpan()
    {
      return SpanExtension.CreateSpan(ref MemoryMarshal.GetReference(source), source.Length);
    }
  }

  /// <summary>
  ///   Span 拓展
  /// </summary>
  /// <param name="source"></param>
  extension(scoped in Span<byte> source)
  {
    /// <summary>
    ///   大小端转换
    /// </summary>
    /// <remarks>
    ///   BADC/CDAB 按 <c>ushort</c> 单元解释缓冲，长度须为偶数；DCBA/ABCD 是整段翻转或恒等，对任意长度有定义。
    /// </remarks>
    /// <param name="mode"></param>
    /// <exception cref="ArgumentException">BADC/CDAB 模式下长度为奇数。</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode" /> 不是已定义的编码模式。</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ApplyEndianness(BigAndSmallEndianEncodingMode mode)
    {
      // 如果是单字节，也就是 byte 类型，所有模式均为恒等
      if (source.Length <= 1) return;

      // 小端模式 初始为 DCBA
      if (BitConverter.IsLittleEndian)
        switch (mode)
        {
          case BigAndSmallEndianEncodingMode.DCBA:
            break;
          case BigAndSmallEndianEncodingMode.ABCD:
            source.Reverse();
            break;

          // 二字节翻转，前后不翻转 DCBA -> BADC
          case BigAndSmallEndianEncodingMode.BADC:
            EnsureEvenLengthForTwoByteModes(source.Length);
            // 解释为ushort，然后整体翻转
            var us = MemoryMarshal.Cast<byte, ushort>(source);
            us.Reverse();
            break;

          // 二字节不翻转，前后翻转 DCBA -> CDAB
          case BigAndSmallEndianEncodingMode.CDAB:
            EnsureEvenLengthForTwoByteModes(source.Length);
            var ushortSpan = MemoryMarshal.Cast<byte, ushort>(source);
            foreach (ref var value in ushortSpan) value = BinaryPrimitives.ReverseEndianness(value);
            break;
          default:
            throw new ArgumentOutOfRangeException(nameof(mode), mode, null);
        }
      // 大端模式 初始为 ABCD
      else
        switch (mode)
        {
          case BigAndSmallEndianEncodingMode.DCBA:
            source.Reverse();
            break;
          case BigAndSmallEndianEncodingMode.ABCD:
            break;

          // 二字节翻转，前后不翻转 ABCD -> BADC
          case BigAndSmallEndianEncodingMode.BADC:
            EnsureEvenLengthForTwoByteModes(source.Length);
            var ushortSpan = MemoryMarshal.Cast<byte, ushort>(source);
            foreach (ref var value in ushortSpan) value = BinaryPrimitives.ReverseEndianness(value);
            break;

          // 二字节不翻转，前后翻转 ABCD -> CDAB
          case BigAndSmallEndianEncodingMode.CDAB:
            EnsureEvenLengthForTwoByteModes(source.Length);
            // 解释为ushort，然后整体翻转
            var us = MemoryMarshal.Cast<byte, ushort>(source);
            us.Reverse();
            break;
          default:
            throw new ArgumentOutOfRangeException(nameof(mode), mode, null);
        }
    }


    /// <summary>
    ///   转换为 short 类型
    /// </summary>
    /// <param name="useBigEndianMode">是否使用大端模式</param>
    /// <returns></returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public short ToInt16(bool useBigEndianMode = false)
    {
      return useBigEndianMode
        ? BinaryPrimitives.ReadInt16BigEndian(source)
        : BinaryPrimitives.ReadInt16LittleEndian(source);
    }

    /// <summary>
    ///   转换为 ushort 类型
    /// </summary>
    /// <param name="useBigEndianMode">是否使用大端模式</param>
    /// <returns></returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ushort ToUInt16(bool useBigEndianMode = false)
    {
      return useBigEndianMode
        ? BinaryPrimitives.ReadUInt16BigEndian(source)
        : BinaryPrimitives.ReadUInt16LittleEndian(source);
    }

    /// <summary>
    ///   转换为 int 类型
    /// </summary>
    /// <param name="useBigEndianMode">是否使用大端模式</param>
    /// <returns></returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int ToInt32(bool useBigEndianMode = false)
    {
      return useBigEndianMode
        ? BinaryPrimitives.ReadInt32BigEndian(source)
        : BinaryPrimitives.ReadInt32LittleEndian(source);
    }

    /// <summary>
    ///   转换为 uint 类型
    /// </summary>
    /// <param name="useBigEndianMode">是否使用大端模式</param>
    /// <returns></returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public uint ToUInt32(bool useBigEndianMode = false)
    {
      return useBigEndianMode
        ? BinaryPrimitives.ReadUInt32BigEndian(source)
        : BinaryPrimitives.ReadUInt32LittleEndian(source);
    }

    /// <summary>
    ///   转换为long类型
    /// </summary>
    /// <param name="useBigEndianMode">是否使用大端模式</param>
    /// <returns></returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public long ToInt64(bool useBigEndianMode = false)
    {
      return useBigEndianMode
        ? BinaryPrimitives.ReadInt64BigEndian(source)
        : BinaryPrimitives.ReadInt64LittleEndian(source);
    }

    /// <summary>
    ///   转换为 ulong 类型
    /// </summary>
    /// <param name="useBigEndianMode">是否使用大端模式</param>
    /// <returns></returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ulong ToUInt64(bool useBigEndianMode = false)
    {
      return useBigEndianMode
        ? BinaryPrimitives.ReadUInt64BigEndian(source)
        : BinaryPrimitives.ReadUInt64LittleEndian(source);
    }

    /// <summary>
    ///   转换为 float 类型
    /// </summary>
    /// <param name="useBigEndianMode">是否使用大端模式</param>
    /// <returns></returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float ToSingle(bool useBigEndianMode = false)
    {
#if NET6_0_OR_GREATER
      return useBigEndianMode
        ? BinaryPrimitives.ReadSingleBigEndian(source)
        : BinaryPrimitives.ReadSingleLittleEndian(source);
#else
      return ToT<float>(source, useBigEndianMode);
#endif
    }

    /// <summary>
    ///   转换为 double 类型
    /// </summary>
    /// <param name="useBigEndianMode">是否使用大端模式</param>
    /// <returns></returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public double ToDouble(bool useBigEndianMode = false)
    {
#if NET6_0_OR_GREATER
      return useBigEndianMode
        ? BinaryPrimitives.ReadDoubleBigEndian(source)
        : BinaryPrimitives.ReadDoubleLittleEndian(source);
#else
      return ToT<double>(source, useBigEndianMode);
#endif
    }

    /// <summary>
    ///   转换到T
    /// </summary>
    /// <param name="useBigEndianMode"></param>
    /// <typeparam name="T"></typeparam>
    /// <returns></returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public T ToT<T>(bool useBigEndianMode = false) where T : unmanaged
    {
      return ToT<T>(source, useBigEndianMode ? BigAndSmallEndianEncodingMode.ABCD : BigAndSmallEndianEncodingMode.DCBA);
    }

    /// <summary>
    ///   转换到T
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <param name="mode"></param>
    /// <returns></returns>
    /// <exception cref="ArgumentException"></exception>
    /// <exception cref="ArgumentOutOfRangeException"></exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public T ToT<T>(BigAndSmallEndianEncodingMode mode) where T : unmanaged
    {
      return mode == NativeMode
        ? MemoryMarshal.Read<T>(source)
        : ToTSlow<T>(source, mode);
    }

    /// <summary>
    ///   写入到 T
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <param name="mode"></param>
    /// <param name="destination"></param>
    /// <returns></returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WriteTo<T>(scoped ref T destination, BigAndSmallEndianEncodingMode mode) where T : unmanaged
    {
      destination = MemoryMarshal.Read<T>(source);
      if (mode != NativeMode)
      {
        ApplyEndiannessSlow(AsByteSpan(ref destination), mode);
      }
    }

#if NET8_0_OR_GREATER
    /// <summary>
    ///   转换为 Int128 类型
    /// </summary>
    /// <param name="useBigEndianMode">是否使用大端模式</param>
    /// <returns></returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Int128 ToInt128(bool useBigEndianMode = false)
    {
      return useBigEndianMode
        ? BinaryPrimitives.ReadInt128BigEndian(source)
        : BinaryPrimitives.ReadInt128LittleEndian(source);
    }

    /// <summary>
    ///   转换为 UInt128 类型
    /// </summary>
    /// <param name="useBigEndianMode">是否使用大端模式</param>
    /// <returns></returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public UInt128 ToUInt128(bool useBigEndianMode = false)
    {
      return useBigEndianMode
        ? BinaryPrimitives.ReadUInt128BigEndian(source)
        : BinaryPrimitives.ReadUInt128LittleEndian(source);
    }

#endif
  }

  #region byte[]

  /// <summary>T 数组扩展。</summary>
  extension<T>(T[] source)
  {
    /// <summary>把数组包装为只读视图（零拷贝）。</summary>
    /// <returns>覆盖整个数组的只读视图。</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ReadOnlySpan<T> AsReadOnlySpan() => new(source);
  }

  /// <summary><c>byte[]</c> 扩展。</summary>
  extension(byte[] source)
  {
    /// <summary>按指定字节序读取 <c>short</c>。</summary>
    /// <param name="useBigEndianMode">是否按大端读取；默认小端。</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public short ToInt16(bool useBigEndianMode = false) => source.AsReadOnlySpan().ToInt16(useBigEndianMode);

    /// <summary>按指定字节序读取 <c>ushort</c>。</summary>
    /// <param name="useBigEndianMode">是否按大端读取；默认小端。</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ushort ToUInt16(bool useBigEndianMode = false) => source.AsReadOnlySpan().ToUInt16(useBigEndianMode);

    /// <summary>按指定字节序读取 <c>int</c>。</summary>
    /// <param name="useBigEndianMode">是否按大端读取；默认小端。</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int ToInt32(bool useBigEndianMode = false) => source.AsReadOnlySpan().ToInt32(useBigEndianMode);

    /// <summary>按指定字节序读取 <c>uint</c>。</summary>
    /// <param name="useBigEndianMode">是否按大端读取；默认小端。</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public uint ToUInt32(bool useBigEndianMode = false) => source.AsReadOnlySpan().ToUInt32(useBigEndianMode);

    /// <summary>按指定字节序读取 <c>long</c>。</summary>
    /// <param name="useBigEndianMode">是否按大端读取；默认小端。</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public long ToInt64(bool useBigEndianMode = false) => source.AsReadOnlySpan().ToInt64(useBigEndianMode);

    /// <summary>按指定字节序读取 <c>ulong</c>。</summary>
    /// <param name="useBigEndianMode">是否按大端读取；默认小端。</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ulong ToUInt64(bool useBigEndianMode = false) => source.AsReadOnlySpan().ToUInt64(useBigEndianMode);

    /// <summary>按指定字节序读取 <c>float</c>。</summary>
    /// <param name="useBigEndianMode">是否按大端读取；默认小端。</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float ToSingle(bool useBigEndianMode = false) => source.AsReadOnlySpan().ToSingle(useBigEndianMode);

    /// <summary>按指定字节序读取 <c>double</c>。</summary>
    /// <param name="useBigEndianMode">是否按大端读取；默认小端。</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public double ToDouble(bool useBigEndianMode = false) => source.AsReadOnlySpan().ToDouble(useBigEndianMode);

    /// <summary>按指定字节序把缓冲解释为 <typeparamref name="T" />。</summary>
    /// <param name="useBigEndianMode">是否按大端解释；默认小端。</param>
    /// <typeparam name="T">目标非托管类型。</typeparam>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public T ToT<T>(bool useBigEndianMode = false) where T : unmanaged =>
      source.AsReadOnlySpan().ToT<T>(useBigEndianMode);

    /// <summary>按指定编码模式把缓冲解释为 <typeparamref name="T" />。</summary>
    /// <param name="mode">编码模式。</param>
    /// <typeparam name="T">目标非托管类型。</typeparam>
    /// <exception cref="ArgumentException"><paramref name="mode" /> 为 BADC/CDAB 且长度为奇数。</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public T ToT<T>(BigAndSmallEndianEncodingMode mode) where T : unmanaged => source.AsReadOnlySpan().ToT<T>(mode);

    /// <summary>按指定编码模式把缓冲写入 <paramref name="destination" />。</summary>
    /// <param name="mode">编码模式。</param>
    /// <param name="destination">目标值。</param>
    /// <typeparam name="T">目标非托管类型。</typeparam>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WriteTo<T>(ref T destination, BigAndSmallEndianEncodingMode mode) where T : unmanaged =>
      source.AsReadOnlySpan().WriteTo(ref destination, mode);

#if NET8_0_OR_GREATER
    /// <summary>
    ///   转换为 Int128 类型
    /// </summary>
    /// <param name="useBigEndianMode">是否使用大端模式</param>
    /// <returns></returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Int128 ToInt128(bool useBigEndianMode = false) => source.AsReadOnlySpan().ToInt128(useBigEndianMode);

    /// <summary>
    ///   转换为 UInt128 类型
    /// </summary>
    /// <param name="useBigEndianMode">是否使用大端模式</param>
    /// <returns></returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public UInt128 ToUInt128(bool useBigEndianMode = false) => source.AsReadOnlySpan().ToUInt128(useBigEndianMode);
#endif
  }

  #endregion
}
