using System;
using System.Buffers;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using CommunityToolkit.HighPerformance;

#pragma warning disable IDE0130
namespace Sb.Extensions.System;

#region 大小端枚举

// ReSharper disable InconsistentNaming
/// <summary>
///   大小端编码方式
/// </summary>
public enum BigAndSmallEndianEncodingMode
{
  /// <summary>
  ///   小端模式
  /// </summary>
  DCBA = 0,

  /// <summary>
  ///   大端模式
  /// </summary>
  ABCD = 1,

  /// <summary>
  ///   前后顺序不变 二字节内部翻转
  /// </summary>
  BADC = 2,

  /// <summary>
  ///   二字节内部不变 前后顺序翻转
  /// </summary>
  CDAB = 3
}

// ReSharper restore InconsistentNaming

#endregion

/// <summary>
///   转换类
/// </summary>
public static partial class SbBitConverter
{
  /// <summary>
  ///   通用 转换
  /// </summary>
  /// <param name="source"></param>
  /// <typeparam name="T"></typeparam>
  extension<T>(scoped ref T source) where T : unmanaged
  {
    /// <summary>
    ///   解释为为 ByteSpan
    /// </summary>
    /// <returns></returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Span<byte> AsByteSpan()
    {
      return SpanExtension.CreateSpan(ref Unsafe.As<T, byte>(ref source), Unsafe.SizeOf<T>());
    }

    /// <summary>
    ///   解释为 ReadOnlyByteSpan
    /// </summary>
    /// <returns></returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ReadOnlySpan<byte> AsReadOnlyByteSpan()
    {
      return MemoryMarshal.AsBytes(SpanExtension.CreateReadOnlySpan(in source));
    }

    /// <summary>
    ///   从字节数据读取值
    /// </summary>
    /// <param name="bs">字节数据</param>
    /// <param name="mode">大小端模式</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ReadFromBytes(ReadOnlySpan<byte> bs, BigAndSmallEndianEncodingMode mode)
    {
      CheckLength(bs, Unsafe.SizeOf<T>());
      source = MemoryMarshal.Read<T>(bs);
      if (mode != NativeMode)
      {
        ApplyEndiannessSlow(source.AsByteSpan(), mode);
      }
    }
  }

  /// <summary>
  ///   通用 转换
  /// </summary>
  /// <param name="source"></param>
  /// <typeparam name="T"></typeparam>
  extension<T>(T source) where T : unmanaged
  {
    /// <summary>
    ///   转换到 byte[]
    /// </summary>
    /// <param name="useBigEndianMode">是否使用大端模式</param>
    /// <returns></returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public byte[] ToByteArray(bool useBigEndianMode = false)
    {
      return ToByteArray(source,
        useBigEndianMode ? BigAndSmallEndianEncodingMode.ABCD : BigAndSmallEndianEncodingMode.DCBA);
    }

    /// <summary>
    ///   转换到 byte[]
    /// </summary>
    /// <param name="mode"></param>
    /// <returns></returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public byte[] ToByteArray(BigAndSmallEndianEncodingMode mode)
    {
      var size = Unsafe.SizeOf<T>();
      var result = new byte[size];
      WriteTo(source, result.AsSpan(), mode);
      return result;
    }

    /// <summary>
    ///   转换到 byte[]
    /// </summary>
    /// <param name="destination"></param>
    /// <param name="mode"></param>
    /// <exception cref="ArgumentOutOfRangeException"></exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WriteTo(scoped in Span<byte> destination, BigAndSmallEndianEncodingMode mode)
    {
      var size = Unsafe.SizeOf<T>();
      if (destination.Length < size)
        throw new ArgumentException("Destination span is too short.", nameof(destination));

#if NET8_0_OR_GREATER
      MemoryMarshal.Write(destination, in source);
#else
      MemoryMarshal.Write(destination, ref source);
#endif
      if (mode != NativeMode)
      {
        ApplyEndiannessSlow(destination[..size], mode);
      }
    }
  }

  /// <summary>
  ///   本机字节序对应的编码模式：小端主机为 DCBA，大端主机为 ABCD
  /// </summary>
  /// <remarks>
  ///   热路径用它短路整段转端；判断走 <see cref="BitConverter.IsLittleEndian" />，分支开销可忽略
  /// </remarks>
  public static BigAndSmallEndianEncodingMode NativeMode => BitConverter.IsLittleEndian
    ? BigAndSmallEndianEncodingMode.DCBA
    : BigAndSmallEndianEncodingMode.ABCD;

  /// <summary>非本机模式的慢路径：读入后按模式转端。刻意不内联，保持本机路径的调用开销最小。</summary>
  [MethodImpl(MethodImplOptions.NoInlining)]
  private static T ToTSlow<T>(in ReadOnlySpan<byte> source, BigAndSmallEndianEncodingMode mode)
    where T : unmanaged
  {
    T value = default;
    source.WriteTo(ref value, mode);
    return value;
  }

  /// <summary>非本机模式的慢路径：按模式转端。刻意不内联，本机模式下不会产生调用。</summary>
  [MethodImpl(MethodImplOptions.NoInlining)]
  private static void ApplyEndiannessSlow(Span<byte> span, BigAndSmallEndianEncodingMode mode)
  {
    span.ApplyEndianness(mode);
  }

  #region 检查长度

  /// <summary>
  ///   检查长度是否符合要求
  /// </summary>
  /// <param name="data">数据</param>
  /// <param name="expectedLength">预期长度</param>
  /// <exception cref="InvalidArrayLengthException"></exception>
  [MethodImpl(MethodImplOptions.AggressiveInlining)]
  public static void CheckLength(ReadOnlySpan<byte> data, int expectedLength)
  {
    if (data.Length < expectedLength) throw new InvalidArrayLengthException(expectedLength, data.Length);
  }

  /// <summary>
  ///   检查长度是否符合要求
  /// </summary>
  /// <param name="data">数据</param>
  /// <param name="expectedLength">预期长度</param>
  /// <exception cref="InvalidArrayLengthException"></exception>
  [MethodImpl(MethodImplOptions.AggressiveInlining)]
  public static void CheckLength(Span<byte> data, int expectedLength)
  {
    if (data.Length < expectedLength) throw new InvalidArrayLengthException(expectedLength, data.Length);
  }

  /// <summary>
  ///   检查长度是否符合要求
  /// </summary>
  /// <param name="data"></param>
  /// <param name="expectedLength"></param>
  /// <exception cref="InvalidArrayLengthException"></exception>
  [MethodImpl(MethodImplOptions.AggressiveInlining)]
  public static void CheckLength(byte[] data, int expectedLength)
  {
    if (data.Length < expectedLength) throw new InvalidArrayLengthException(expectedLength, data.Length);
  }

  #endregion

  #region Memory 转换

  /// <summary>为 <see cref="Memory{T}" /> 提供按元素类型重新解释的扩展方法。</summary>
  /// <param name="source">源内存。</param>
  /// <typeparam name="TFrom">源元素类型。</typeparam>
  extension<TFrom>(in Memory<TFrom> source) where TFrom : unmanaged
  {
    /// <summary>零拷贝地把内存重新解释为另一种元素类型。</summary>
    /// <typeparam name="TTo">目标元素类型。</typeparam>
    /// <returns>共享底层存储的新 <see cref="Memory{T}" /> 视图。</returns>
    public Memory<TTo> Cast<TTo>()
      where TTo : unmanaged
    {
      if (typeof(TFrom) == typeof(TTo))
      {
        return (Memory<TTo>)(object)source;
      }

      return new CastMemoryManager<TFrom, TTo>(source).Memory;
    }
  }

  /// <summary>把 <see cref="Memory{T}" /> 按元素类型重新解释的 <see cref="MemoryManager{T}" />。</summary>
  /// <typeparam name="TFrom">源类型。</typeparam>
  /// <typeparam name="TTo">目标类型。</typeparam>
  /// <param name="memory">源内存。</param>
  private sealed class CastMemoryManager<TFrom, TTo>(Memory<TFrom> memory) : MemoryManager<TTo>
    where TFrom : unmanaged
    where TTo : unmanaged
  {
    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
    }

    /// <inheritdoc />
    public override Span<TTo> GetSpan() => MemoryMarshal.Cast<TFrom, TTo>(memory.Span);

    /// <inheritdoc />
    public override MemoryHandle Pin(int elementIndex = 0)
    {
      var byteOffset = elementIndex * Unsafe.SizeOf<TTo>();
      var shiftedOffset = Math.DivRem(byteOffset, Unsafe.SizeOf<TFrom>(), out var remainder);

      if (remainder != 0)
      {
        throw new ArgumentException("The input index doesn't result in an aligned item access", nameof(elementIndex));
      }

      return memory[shiftedOffset..].Pin();
    }

    /// <inheritdoc />
    public override void Unpin()
    {
    }
  }

  #endregion
}

#region 长度错误异常

/// <summary>
///   数组长度和预期不一致错误
/// </summary>
/// <param name="expectedLength">预期长度</param>
/// <param name="actualLength">真实长度</param>
public class InvalidArrayLengthException(int expectedLength, int actualLength)
  : Exception($"Invalid array length. Expected: {expectedLength}, Actual: {actualLength}")
{
  /// <summary>
  ///   预期长度
  /// </summary>
  public int ExpectedLength { get; } = expectedLength;

  /// <summary>
  ///   真实长度
  /// </summary>
  public int ActualLength { get; } = actualLength;
}

#endregion
