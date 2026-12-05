using System;
using System.Buffers;
using System.IO;

namespace Sb.Extensions.System.Buffers;

/// <summary><see cref="FixedSizeRingBuffer{T}" /> 的流读写扩展，仅用于元素类型为 <see cref="byte" /> 的缓冲区。</summary>
/// <remarks>
///   读写都以缓冲区当前状态为边界：<see cref="ReadFromStream" /> 最多填充到剩余空位，
///   <see cref="WriteToStream" /> 写出全部已存数据。绕圈的物理不连续段由临时缓冲拼接，流 I/O 本身远慢于这一次拷贝。
/// </remarks>
public static class FixedSizeRingBufferStreamExtensions
{
  /// <summary>从流中读取数据追加到缓冲区末尾，最多填充到剩余空位为止。</summary>
  /// <param name="buffer">目标缓冲区。</param>
  /// <param name="stream">数据来源流。</param>
  /// <returns>实际读取的字节数；流先结束或缓冲区已满时小于请求量。</returns>
  /// <remarks>循环补读，避免单次 <c>Stream.Read</c> 短读导致静默少读。</remarks>
  public static int ReadFromStream(this FixedSizeRingBuffer<byte> buffer, Stream stream)
  {
    var free = buffer.Capacity - buffer.Count;
    if (free == 0)
    {
      return 0;
    }

    var rented = SbArrayPool.Rent(free);
    try
    {
      int total;
      for (total = 0; total < free;)
      {
        var read = stream.Read(rented, total, free - total);
        if (read <= 0)
        {
          // 流结束
          break;
        }

        total += read;
      }

      buffer.AddLastRange(rented.AsSpan(0, total));
      return total;
    }
    finally
    {
      SbArrayPool.Return(rented);
    }
  }

  /// <summary>将缓冲区内全部数据写入流。</summary>
  /// <param name="buffer">数据来源缓冲区。</param>
  /// <param name="stream">目标流。</param>
  public static void WriteToStream(this FixedSizeRingBuffer<byte> buffer, Stream stream)
  {
    var span = buffer.WrittenSpan;
    if (span.Length == 0)
    {
      return;
    }

    // WrittenSpan 绕圈时是两段不连续视图，而流写入接口只接受单段序列
    var rented = SbArrayPool.Rent(span.Length);
    try
    {
      span.CopyTo(rented);
      stream.Write(rented, 0, span.Length);
    }
    finally
    {
      SbArrayPool.Return(rented);
    }
  }
}
