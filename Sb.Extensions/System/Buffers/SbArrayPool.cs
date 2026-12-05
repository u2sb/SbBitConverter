using System;
using System.Buffers;

namespace Sb.Extensions.System.Buffers;

/// <summary><see cref="ArrayPool{T}" /> 的包装，提供带可选清零的字节数组租用与归还。</summary>
/// <remarks>默认归还不清零（热路径零成本）；敏感数据可传 <c>clearArray: true</c> 在归还前整块清零（O(n)）。</remarks>
public static class SbArrayPool
{
  private static readonly ArrayPool<byte> Pool = ArrayPool<byte>.Create();

  /// <summary>从池中租用至少 <paramref name="minimumLength" /> 字节的数组；长度小于等于 0 时返回空数组。</summary>
  /// <param name="minimumLength">最小数组长度。</param>
  /// <returns>租用的字节数组，实际长度可能大于请求值。</returns>
  public static byte[] Rent(int minimumLength) => minimumLength <= 0 ? [] : Pool.Rent(minimumLength);

  /// <summary>把字节数组归还到池中，不清零；数组为 <see langword="null" /> 或空时不做任何事。</summary>
  /// <param name="array">要归还的字节数组。</param>
  public static void Return(byte[]? array) => Return(array, false);

  /// <summary>把字节数组归还到池中，可选择归还前整块清零。</summary>
  /// <param name="array">要归还的字节数组；<see langword="null" /> 或空数组不执行任何操作。</param>
  /// <param name="clearArray">为 <see langword="true" /> 时在归还前清零（O(n)）；默认 <see langword="false" /> 以保持热路径零开销。</param>
  public static void Return(byte[]? array, bool clearArray)
  {
    if (array is null || array.Length == 0)
    {
      return;
    }

    if (clearArray)
    {
      Array.Clear(array, 0, array.Length);
    }

    Pool.Return(array);
  }
}
