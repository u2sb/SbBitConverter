using System;

namespace Sb.Extensions.System.Buffers;

/// <summary>环形缓冲写端：形状接近 <c>IBufferWriter&lt;T&gt;</c>，但不声明该接口（固定环无法保证连续段长度）。</summary>
/// <typeparam name="T">元素类型（须为 unmanaged）。</typeparam>
/// <remarks>
///   <see cref="GetMemory" /> / <see cref="GetSpan" /> 只返回当前 Tail 到数组末尾的连续段，不会自动回绕、不会拼接两段，
///   长度可能短于请求值；<see cref="Advance" /> 是唯一提交点。只允许单写者调用。
/// </remarks>
public sealed class RingBufferWriter<T> where T : unmanaged
{
  private SpscRingBuffer<T> _ring;

  // 最近一次提交的数据范围（逻辑位置与长度），供发布事件时构造窗口
  private uint _lastStart;
  private int _lastLength;

  /// <summary>创建写端并绑定接收环。</summary>
  /// <param name="ring">目标环。</param>
  /// <exception cref="ArgumentNullException"><paramref name="ring" /> 为 <see langword="null" />。</exception>
  public RingBufferWriter(SpscRingBuffer<T> ring)
  {
    _ring = ring ?? throw new ArgumentNullException(nameof(ring));
  }

  /// <summary>当前环容量。</summary>
  public int Capacity => _ring.Capacity;

  /// <summary>最近一次提交的起点（逻辑位置）。</summary>
  public uint LastCommitStart => _lastStart;

  /// <summary>最近一次提交的长度；<see cref="Write" /> 记录整批长度。</summary>
  public int LastCommitLength => _lastLength;

  /// <summary>获取一段连续可写内存（可能短于 <paramref name="maxLength" />）。</summary>
  /// <param name="maxLength">期望的最大长度。</param>
  /// <returns>从 Tail 到数组末尾的连续段。</returns>
  public Memory<T> GetMemory(int maxLength) => _ring.GetWriteMemory(maxLength);

  /// <summary>获取一段连续可写 Span（可能短于 <paramref name="maxLength" />）。</summary>
  /// <param name="maxLength">期望的最大长度。</param>
  /// <returns>从 Tail 到数组末尾的连续段。</returns>
  public Span<T> GetSpan(int maxLength) => _ring.GetWriteSpan(maxLength);

  /// <summary>提交最近一次获取的写段；写入超出空余时覆盖最旧数据。</summary>
  /// <param name="count">实际写入元素数。</param>
  public void Advance(int count)
  {
    if (_ring.TryCommit(count, out var start))
    {
      _lastStart = unchecked((uint)start);
      _lastLength = count;
    }
  }

  /// <summary>便利写入：内部循环处理尾部回绕，一次调用完成全部提交。</summary>
  /// <param name="data">待写入数据。</param>
  public void Write(ReadOnlySpan<T> data)
  {
    if (data.IsEmpty)
    {
      return;
    }

    var start = _ring.Tail;
    var total = data.Length;

    while (!data.IsEmpty)
    {
      var span = _ring.GetWriteSpan(data.Length);
      data[..span.Length].CopyTo(span);
      _ring.TryCommit(span.Length, out _);
      data = data[span.Length..];
    }

    // 整批作为一次发布区间（即使内部多次提交）
    _lastStart = start;
    _lastLength = total;
  }

  /// <summary>接收环容量变更时换绑到新环。</summary>
  /// <param name="ring">新环。</param>
  /// <exception cref="ArgumentNullException"><paramref name="ring" /> 为 <see langword="null" />。</exception>
  public void Attach(SpscRingBuffer<T> ring) => _ring = ring ?? throw new ArgumentNullException(nameof(ring));
}
