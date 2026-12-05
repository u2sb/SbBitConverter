using System;
using System.Buffers;
using System.Threading;

namespace Sb.Extensions.System.Buffers;

/// <summary>池化的 <see cref="IBufferWriter{T}" /> 实现；必须用 using 或显式 Dispose。</summary>
/// <remarks>Dispose 时归还数组到池；默认不清零，敏感数据置 <see cref="ClearOnDispose" /> 为 <see langword="true" />。Advance 校验负值与越界，Dispose 后入口抛 <see cref="ObjectDisposedException" />。</remarks>
public sealed class PooledBufferWriter : IBufferWriter<byte>, IDisposable
{
  /// <summary>数组长度上限（<c>Array.MaxLength</c> 的兼容常量，ns2.0 无 BCL 版本）。</summary>
  private const int ArrayMaxLength = 0x7FFFFFC7;

  private byte[]? _buffer;

  /// <summary>初始化 writer，并租用至少 <paramref name="minimumLength" /> 字节的缓冲。</summary>
  /// <param name="minimumLength">初始最小容量，必须大于 0。</param>
  /// <exception cref="ArgumentOutOfRangeException"><paramref name="minimumLength" /> 小于等于 0。</exception>
  public PooledBufferWriter(int minimumLength = 1024)
  {
    if (minimumLength <= 0)
    {
      throw new ArgumentOutOfRangeException(nameof(minimumLength), minimumLength,
        "初始容量必须大于 0。");
    }

    _buffer = SbArrayPool.Rent(minimumLength);
  }

  /// <summary>
  ///   归还底层缓冲前是否清零（默认 <see langword="false" />）。
  ///   <para>设为 <see langword="true" /> 时 Dispose 会 <c>Array.Clear</c> 整块缓冲（O(n)）；敏感数据场景使用。</para>
  /// </summary>
  public bool ClearOnDispose { get; set; }

  /// <summary>已写入部分的内存视图。</summary>
  /// <exception cref="ObjectDisposedException">writer 已释放。</exception>
  public ReadOnlyMemory<byte> WrittenMemory => Buffer.AsMemory(0, WrittenCount);

  /// <summary>已写入部分的 Span 视图。</summary>
  /// <exception cref="ObjectDisposedException">writer 已释放。</exception>
  public ReadOnlySpan<byte> WrittenSpan => Buffer.AsSpan(0, WrittenCount);

  /// <summary>已写入的字节数。</summary>
  public int WrittenCount { get; private set; }

  /// <summary>底层数组缓冲区（只读属性；释放后访问抛 <see cref="ObjectDisposedException" />）。</summary>
  /// <exception cref="ObjectDisposedException">writer 已释放。</exception>
  public byte[] RawBuffer => Buffer;

  /// <summary>当前底层缓冲（Dispose 后为 <see langword="null" />）。</summary>
  private byte[] Buffer => _buffer ?? throw new ObjectDisposedException(nameof(PooledBufferWriter));

  /// <summary>将已写入的字节数增加 <paramref name="count" />。</summary>
  /// <param name="count">实际写入的字节数；负数抛 <see cref="ArgumentOutOfRangeException" />，越过可写范围抛 <see cref="InvalidOperationException" />。</param>
  public void Advance(int count)
  {
    var buffer = Buffer;

    if (count < 0)
    {
      throw new ArgumentOutOfRangeException(nameof(count), count, "Advance 的 count 不能为负数。");
    }

    if (count > buffer.Length - WrittenCount)
    {
      throw new InvalidOperationException(
        $"Advance({count}) 超出可写范围（剩余 {buffer.Length - WrittenCount} 字节）。");
    }

    WrittenCount += count;
  }

  /// <summary>获取可写内存。</summary>
  /// <param name="sizeHint">期望的最小可写长度；0 表示任意非空长度。</param>
  /// <exception cref="ArgumentOutOfRangeException"><paramref name="sizeHint" /> 为负数。</exception>
  /// <exception cref="ObjectDisposedException">writer 已释放。</exception>
  public Memory<byte> GetMemory(int sizeHint = 0)
  {
    EnsureCapacity(sizeHint);
    return _buffer!.AsMemory(WrittenCount);
  }

  /// <summary>获取可写 Span。</summary>
  /// <param name="sizeHint">期望的最小可写长度；0 表示任意非空长度。</param>
  /// <exception cref="ArgumentOutOfRangeException"><paramref name="sizeHint" /> 为负数。</exception>
  /// <exception cref="ObjectDisposedException">writer 已释放。</exception>
  public Span<byte> GetSpan(int sizeHint = 0)
  {
    EnsureCapacity(sizeHint);
    return _buffer!.AsSpan(WrittenCount);
  }

  /// <summary>释放资源，归还底层数组到池（幂等；<see cref="ClearOnDispose" /> 为 true 时先清零）。</summary>
  public void Dispose()
  {
    // 唯一归还闸门：并发/重复 Dispose 也只会归还一次。
    var buffer = Interlocked.Exchange(ref _buffer, null);
    if (buffer is not null)
    {
      SbArrayPool.Return(buffer, ClearOnDispose);
    }
  }

  private void EnsureCapacity(int sizeHint)
  {
    var buffer = Buffer;

    if (sizeHint < 0)
    {
      throw new ArgumentOutOfRangeException(nameof(sizeHint), sizeHint, "sizeHint 不能为负数。");
    }

    var required = (long)WrittenCount + Math.Max(sizeHint, 1);
    if (required <= buffer.Length)
    {
      return;
    }

    if (required > ArrayMaxLength)
    {
      throw new OutOfMemoryException($"所需的缓冲长度 {required} 超出数组上限 {ArrayMaxLength}。");
    }

    var newSize = Math.Min(ArrayMaxLength, Math.Max((long)buffer.Length * 2, required));

    // 先租新后还旧：Rent 失败时旧缓冲仍可用、对象不失效。
    var newBuffer = SbArrayPool.Rent((int)newSize);
    buffer.AsSpan(0, WrittenCount).CopyTo(newBuffer);
    _buffer = newBuffer;
    SbArrayPool.Return(buffer, ClearOnDispose);
  }
}
