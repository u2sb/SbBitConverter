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
  /// <summary>
  ///   float 拓展
  /// </summary>
  /// <param name="source"></param>
  extension(float source)
  {
    /// <summary>
    ///   应用大小端
    /// </summary>
    /// <param name="useBigEndianMode"></param>
    /// <returns></returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float WithEndianness(bool useBigEndianMode = false)
    {
#if NET8_0_OR_GREATER
      // 仅当主机字节序与目标字节序不一致时才需要翻转；与旧实现（span 往返 + ApplyEndianness）语义一致。
      return BitConverter.IsLittleEndian == useBigEndianMode
        ? BitConverter.UInt32BitsToSingle(
          BinaryPrimitives.ReverseEndianness(BitConverter.SingleToUInt32Bits(source)))
        : source;
#else
      var span = source.AsReadOnlyByteSpan();
      return span.ToT<float>(useBigEndianMode);
#endif
    }
  }

  /// <summary>
  ///   float 拓展
  /// </summary>
  /// <param name="source"></param>
  extension(scoped ref float source)
  {
    /// <summary>
    ///   应用大小端
    /// </summary>
    /// <param name="useBigEndianMode"></param>
    /// <returns></returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ApplyEndianness(bool useBigEndianMode = false)
    {
      if (BitConverter.IsLittleEndian == useBigEndianMode)
      {
        var span = source.AsByteSpan();
        span.ApplyEndianness(useBigEndianMode
          ? BigAndSmallEndianEncodingMode.ABCD
          : BigAndSmallEndianEncodingMode.DCBA);
      }
    }
  }

  /// <summary>
  ///   float 拓展
  /// </summary>
  /// <param name="source"></param>
  extension(scoped in float source)
  {
    /// <summary>
    ///   解释为 ReadOnlyByteSpan
    /// </summary>
    /// <returns></returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ReadOnlySpan<byte> AsReadOnlyByteSpan()
    {
      return MemoryMarshal.AsBytes(SpanExtension.CreateReadOnlySpan(in source));
    }
  }

  /// <summary>
  ///   double 拓展
  /// </summary>
  /// <param name="source"></param>
  extension(double source)
  {
    /// <summary>
    ///   应用大小端
    /// </summary>
    /// <param name="useBigEndianMode"></param>
    /// <returns></returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public double WithEndianness(bool useBigEndianMode = false)
    {
#if NET8_0_OR_GREATER
      // 仅当主机字节序与目标字节序不一致时才需要翻转；与旧实现（span 往返 + ApplyEndianness）语义一致。
      return BitConverter.IsLittleEndian == useBigEndianMode
        ? BitConverter.UInt64BitsToDouble(
          BinaryPrimitives.ReverseEndianness(BitConverter.DoubleToUInt64Bits(source)))
        : source;
#else
      var span = source.AsReadOnlyByteSpan();
      return span.ToT<double>(useBigEndianMode);
#endif
    }
  }

  /// <summary>
  ///   double 拓展
  /// </summary>
  /// <param name="source"></param>
  extension(scoped ref double source)
  {
    /// <summary>
    ///   应用大小端
    /// </summary>
    /// <param name="useBigEndianMode"></param>
    /// <returns></returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ApplyEndianness(bool useBigEndianMode = false)
    {
      if (BitConverter.IsLittleEndian == useBigEndianMode)
      {
        var span = source.AsByteSpan();
        span.ApplyEndianness(useBigEndianMode
          ? BigAndSmallEndianEncodingMode.ABCD
          : BigAndSmallEndianEncodingMode.DCBA);
      }
    }
  }

  /// <summary>
  ///   double 拓展
  /// </summary>
  /// <param name="source"></param>
  extension(scoped in double source)
  {
    /// <summary>
    ///   解释为 ReadOnlyByteSpan
    /// </summary>
    /// <returns></returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ReadOnlySpan<byte> AsReadOnlyByteSpan()
    {
      return MemoryMarshal.AsBytes(SpanExtension.CreateReadOnlySpan(in source));
    }
  }

#if NET6_0_OR_GREATER
  #region Half

  extension(Half source)
  {
    /// <summary>
    ///   应用大小端
    /// </summary>
    /// <param name="useBigEndianMode"></param>
    /// <returns></returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Half WithEndianness(bool useBigEndianMode = false)
    {
      var span = source.AsReadOnlyByteSpan();
      return span.ToT<Half>(useBigEndianMode);
    }
  }

  /// <summary>
  ///   Half 拓展
  /// </summary>
  /// <param name="source"></param>
  extension(scoped ref Half source)
  {
    /// <summary>
    ///   应用大小端
    /// </summary>
    /// <param name="useBigEndianMode"></param>
    /// <returns></returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ApplyEndianness(bool useBigEndianMode = false)
    {
      if (BitConverter.IsLittleEndian == useBigEndianMode)
      {
        var span = source.AsByteSpan();
        span.ApplyEndianness(useBigEndianMode
          ? BigAndSmallEndianEncodingMode.ABCD
          : BigAndSmallEndianEncodingMode.DCBA);
      }
    }
  }

  /// <summary>
  ///   Half 拓展
  /// </summary>
  /// <param name="source"></param>
  extension(scoped in Half source)
  {
    /// <summary>
    ///   解释为 ReadOnlyByteSpan
    /// </summary>
    /// <returns></returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ReadOnlySpan<byte> AsReadOnlyByteSpan() =>
      MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(ref Unsafe.AsRef(in source), 1));
  }

  #endregion
#endif
}
