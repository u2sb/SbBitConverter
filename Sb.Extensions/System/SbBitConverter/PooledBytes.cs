using System;
using System.Threading;
using Sb.Extensions.System.Buffers;

#pragma warning disable IDE0130
namespace Sb.Extensions.System;

/// <summary>从 <see cref="SbArrayPool" /> 租出的字节缓冲句柄，携带有效负载长度。</summary>
/// <remarks><see cref="Length" /> 是有效负载长度（池返回的数组可能更长，不能直接用 <c>buffer.Length</c>）；引用类型配合 <c>Interlocked.Exchange</c> 保证释放幂等，并发 Dispose 只归还一次。</remarks>
public sealed class PooledBytes : IDisposable
{
  private byte[]? _buffer;

  /// <summary>初始化句柄；参数为空或长度越界时抛 <see cref="ArgumentException" />。</summary>
  /// <param name="buffer">从池租出的缓冲。</param>
  /// <param name="length">有效负载长度，须在 <c>[0, buffer.Length]</c> 内。</param>
  public PooledBytes(byte[] buffer, int length)
  {
    if (buffer is null)
    {
      throw new ArgumentNullException(nameof(buffer));
    }

    if ((uint)length > (uint)buffer.Length)
    {
      throw new ArgumentOutOfRangeException(nameof(length), length,
        $"有效负载长度必须在 [0, {buffer.Length}] 内（buffer.Length = {buffer.Length}）。");
    }

    _buffer = buffer;
    Length = length;
  }

  /// <summary>有效负载长度。</summary>
  public int Length { get; }

  /// <summary>
  ///   归还底层缓冲前是否清零（默认 <see langword="false" />）。
  ///   <para>设为 <see langword="true" /> 时 <see cref="Dispose" /> 会 <c>Array.Clear</c> 整块缓冲（O(n)）；敏感数据场景使用。</para>
  /// </summary>
  public bool ClearOnDispose { get; set; }

  /// <summary>有效负载的只读视图。释放后访问将抛 <see cref="ObjectDisposedException" />。</summary>
  /// <exception cref="ObjectDisposedException">句柄已释放。</exception>
  public ReadOnlySpan<byte> Span => _buffer is null
    ? throw new ObjectDisposedException(nameof(PooledBytes))
    : _buffer.AsSpan(0, Length);

  /// <summary>把缓冲归还到池；重复或并发调用只归还一次。</summary>
  /// <remarks>有效负载长度为 0 时没有缓冲可归还，仅标记为已释放。通过 <c>Interlocked.Exchange</c> 领取引用，保证只有一次归还。</remarks>
  public void Dispose()
  {
    var buffer = Interlocked.Exchange(ref _buffer, null);
    if (buffer is not null)
    {
      SbArrayPool.Return(buffer, ClearOnDispose);
    }
  }

  /// <summary>隐式转换为有效负载视图。</summary>
  /// <param name="pooled">句柄。</param>
  public static implicit operator ReadOnlySpan<byte>(PooledBytes pooled) => pooled.Span;
}
