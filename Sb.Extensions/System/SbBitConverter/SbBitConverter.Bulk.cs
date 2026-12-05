using System;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

#pragma warning disable IDE0130
namespace Sb.Extensions.System;

public static partial class SbBitConverter
{
  /// <summary>
  ///   定长容器的<strong>整体</strong>读写路径（批量转端）。
  ///   <para>
  ///     与既有逐元素 <c>ToT&lt;T&gt;(mode)</c> / <c>WriteTo&lt;T&gt;(…)</c> 的差别：
  ///     先把整个负载一次 <c>CopyTo</c>（向量化 memcpy），再<strong>按元素尺寸</strong>就地应用大小端，
  ///     从而把「每元素一次的尺寸校验 + mode 分派」降为「每次调用一次」。
  ///   </para>
  ///   <para>
  ///     ⚠️ 奇数元素尺寸在任何模式下都会抛 <see cref="ArgumentException" />，<strong>包括本应无操作的 <c>DCBA</c></strong>
  ///     —— 这是既有行为（校验位于 mode 分派之前），必须原样保留。
  ///   </para>
  /// </summary>
  /// <summary>把字节数据整体读入定长容器，并按 <paramref name="mode" /> 逐元素转换。</summary>
  /// <typeparam name="T">元素类型。</typeparam>
  /// <param name="source">源字节。</param>
  /// <param name="destination">容器内存（长度须与负载元素数一致）。</param>
  /// <param name="elementSize">元素字节数（来自特性声明，可能不同于 <c>Unsafe.SizeOf&lt;T&gt;()</c>）。</param>
  /// <param name="mode">编码模式。</param>
  /// <exception cref="InvalidArrayLengthException">源字节长度不足。</exception>
  /// <exception cref="ArgumentException">元素字节数为奇数。</exception>
  /// <exception cref="ArgumentOutOfRangeException">编码模式非法。</exception>
  [MethodImpl(MethodImplOptions.AggressiveInlining)]
  public static void ReadBulk<T>(
    ReadOnlySpan<byte> source,
    Span<T> destination,
    int elementSize,
    BigAndSmallEndianEncodingMode mode)
    where T : unmanaged
  {
    var bytes = MemoryMarshal.AsBytes(destination);
    CheckLength(source, bytes.Length);
    source[..bytes.Length].CopyTo(bytes);
    ApplyEndiannessPerElement(bytes, elementSize, mode);
  }

  /// <summary>把定长容器的整体内容按 <paramref name="mode" /> 逐元素转换后写出。</summary>
  /// <typeparam name="T">元素类型。</typeparam>
  /// <param name="source">容器内存。</param>
  /// <param name="destination">目标字节缓冲。</param>
  /// <param name="elementSize">元素字节数（来自特性声明）。</param>
  /// <param name="mode">编码模式。</param>
  /// <exception cref="InvalidArrayLengthException">目标字节缓冲长度不足。</exception>
  /// <exception cref="ArgumentException">元素字节数为奇数。</exception>
  /// <exception cref="ArgumentOutOfRangeException">编码模式非法。</exception>
  [MethodImpl(MethodImplOptions.AggressiveInlining)]
  public static void WriteBulk<T>(
    ReadOnlySpan<T> source,
    Span<byte> destination,
    int elementSize,
    BigAndSmallEndianEncodingMode mode)
    where T : unmanaged
  {
    var bytes = MemoryMarshal.AsBytes(source);
    CheckLength(destination, bytes.Length);
    bytes.CopyTo(destination);
    ApplyEndiannessPerElement(destination[..bytes.Length], elementSize, mode);
  }

  /// <summary>
  ///   按元素尺寸就地应用大小端。语义与逐元素调用既有 <c>ApplyEndianness(mode)</c> 一致，
  ///   但把 mode 分派提升到循环之外，并对可统一的模式改用整缓冲单次扫描。
  /// </summary>
  /// <param name="buffer">待转换的字节缓冲（长度须为 <paramref name="elementSize" /> 的整数倍）。</param>
  /// <param name="elementSize">元素字节数。</param>
  /// <param name="mode">编码模式。</param>
  /// <exception cref="ArgumentException">元素字节数为奇数。</exception>
  /// <exception cref="ArgumentOutOfRangeException">编码模式非法。</exception>
  public static void ApplyEndiannessPerElement(
    Span<byte> buffer,
    int elementSize,
    BigAndSmallEndianEncodingMode mode)
  {
    // 单字节元素，4 种模式均恒等（与既有 ApplyEndianness 的 size == 1 快路径一致）。
    // 空缓冲同样直接返回（零次元素迭代即零次校验）。
    if (buffer.Length == 0 || elementSize == 1)
    {
      return;
    }

    // 既有行为：奇数元素尺寸抛异常，且该校验位于 mode 分派之前 —— DCBA 也抛。
    if (elementSize % 2 != 0)
    {
      throw new ArgumentException("Data length must be even.");
    }

    if (BitConverter.IsLittleEndian)
    {
      // 小端主机：本机字节序即 DCBA
      switch (mode)
      {
        case BigAndSmallEndianEncodingMode.DCBA: // 本机布局即目标 → 纯 memcpy，已在上游完成
          return;
        case BigAndSmallEndianEncodingMode.ABCD:
          ReverseEachElement(buffer, elementSize);
          return;
        case BigAndSmallEndianEncodingMode.BADC:
          ReverseWordOrderEachElement(buffer, elementSize);
          return;
        case BigAndSmallEndianEncodingMode.CDAB:
          SwapBytesWithinEachWord(buffer);
          return;
        default:
          throw new ArgumentOutOfRangeException(nameof(mode), mode, null);
      }
    }

    // 大端主机：本机字节序即 ABCD
    switch (mode)
    {
      case BigAndSmallEndianEncodingMode.ABCD:
        return;
      case BigAndSmallEndianEncodingMode.DCBA:
        ReverseEachElement(buffer, elementSize);
        return;
      case BigAndSmallEndianEncodingMode.BADC:
        SwapBytesWithinEachWord(buffer);
        return;
      case BigAndSmallEndianEncodingMode.CDAB:
        ReverseWordOrderEachElement(buffer, elementSize);
        return;
      default:
        throw new ArgumentOutOfRangeException(nameof(mode), mode, null);
    }
  }

  /// <summary>逐元素整段翻转（mode 分派已在调用方完成）。</summary>
  /// <remarks><c>elementSize</c> 为 2/4/8 时走原生 bswap 或共用 CDAB 的 SWAR 内核，其余尺寸退化为逐元素 <c>Slice(...).Reverse()</c>。</remarks>
  private static void ReverseEachElement(Span<byte> buffer, int elementSize)
  {
    var length = buffer.Length;

    // 非整倍数长度先走边改边抛路径：处理完完整元素后抛 ArgumentOutOfRangeException，已改写的元素保持改写。
    if (length % elementSize != 0)
    {
      ReverseEachElementWithPartialWrite(buffer, elementSize);
      return;
    }

    switch (elementSize)
    {
      case 2:
        // 2 字节元素下整段翻转即交换每个二字节单元内部字节，与 CDAB 同一操作，共用内核。
        SwapBytesWithinEachWord(buffer);
        return;

      case 4:
      {
        var words = MemoryMarshal.Cast<byte, uint>(buffer);
        for (var i = 0; i < words.Length; i++)
        {
          words[i] = BinaryPrimitives.ReverseEndianness(words[i]);
        }

        return;
      }

      case 8:
      {
        var words = MemoryMarshal.Cast<byte, ulong>(buffer);
        for (var i = 0; i < words.Length; i++)
        {
          words[i] = BinaryPrimitives.ReverseEndianness(words[i]);
        }

        return;
      }
    }

    // 其他尺寸（3/6/12/16…）：保持原通用路径
    for (var offset = 0; offset < length; offset += elementSize)
    {
      buffer.Slice(offset, elementSize).Reverse();
    }
  }

  /// <summary>处理完所有完整元素后抛 <see cref="ArgumentOutOfRangeException" />，已处理元素保持改写。</summary>
  private static void ReverseEachElementWithPartialWrite(Span<byte> buffer, int elementSize)
  {
    var offset = 0;
    for (; offset + elementSize <= buffer.Length; offset += elementSize)
    {
      buffer.Slice(offset, elementSize).Reverse();
    }

    throw new ArgumentOutOfRangeException();
  }

  /// <summary>逐元素翻转「二字节单元」的先后顺序（单元内部不变）。</summary>
  private static void ReverseWordOrderEachElement(Span<byte> buffer, int elementSize)
  {
    for (var offset = 0; offset < buffer.Length; offset += elementSize)
    {
      MemoryMarshal.Cast<byte, ushort>(buffer.Slice(offset, elementSize)).Reverse();
    }
  }

  /// <summary>交换每个二字节单元内部的字节；与元素边界无关，整个缓冲一次扫描。</summary>
  /// <remarks>64 位 SWAR 一次处理 4 个二字节单元。长度非偶数时末尾残留 1 字节被忽略（与 <c>MemoryMarshal.Cast&lt;byte, ushort&gt;</c> 截断行为一致）。</remarks>
  private static void SwapBytesWithinEachWord(Span<byte> buffer)
  {
    var words = MemoryMarshal.Cast<byte, ulong>(buffer);
    for (var i = 0; i < words.Length; i++)
    {
      var w = words[i];
      words[i] = ((w & 0x00FF00FF00FF00FFUL) << 8) | ((w & 0xFF00FF00FF00FF00UL) >> 8);
    }

    // 尾部：Cast 已截断，剩 0~7 字节；按整二字节单元继续交换，残留 1 字节忽略。
    for (var i = words.Length * 8; i + 2 <= buffer.Length; i += 2)
    {
      (buffer[i], buffer[i + 1]) = (buffer[i + 1], buffer[i]);
    }
  }
}
