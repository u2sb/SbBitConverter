using System;
#pragma warning disable IDE0130
namespace Sb.Extensions.System;

/// <summary>
///   浮点数拓展
/// </summary>
public static class FloatExtension
{
  /// <summary><see cref="float" /> 默认相对容差（1e-6）。</summary>
  public const float DefaultRelativeTolerance = 1e-6f;

  /// <summary><see cref="float" /> 默认绝对容差（1e-6），用于接近 0 的量级。</summary>
  public const float DefaultAbsoluteTolerance = 1e-6f;

  /// <summary><see cref="double" /> 默认相对容差（1e-12）。</summary>
  public const double DefaultDoubleRelativeTolerance = 1e-12;

  /// <summary><see cref="double" /> 默认绝对容差（1e-12），用于接近 0 的量级。</summary>
  public const double DefaultDoubleAbsoluteTolerance = 1e-12;

  extension(float f)
  {
    /// <summary>判断两个 <see cref="float" /> 值是否在默认容差内相等：<c>|a-b| &lt;= max(1e-6, 1e-6 * max(|a|, |b|))</c>。</summary>
    /// <remarks>NaN 与任何值（含自身）都不相等；同号无穷大相等；<c>+0</c> 与 <c>-0</c> 相等。</remarks>
    public bool IsEquals(float other) =>
      FloatExtension.IsEqualsCore(f, other, DefaultRelativeTolerance, DefaultAbsoluteTolerance);

    /// <summary>使用显式容差判断两个 <see cref="float" /> 值是否相等。</summary>
    /// <param name="other">另一个值。</param>
    /// <param name="relativeTolerance">相对容差，须 &gt;= 0，与 <c>max(|a|, |b|)</c> 相乘。</param>
    /// <param name="absoluteTolerance">绝对容差，须 &gt;= 0，用于接近 0 的量级。</param>
    public bool IsEquals(float other, float relativeTolerance, float absoluteTolerance)
    {
      if (relativeTolerance < 0)
      {
        throw new ArgumentOutOfRangeException(nameof(relativeTolerance), relativeTolerance, "相对容差不能为负。");
      }

      if (absoluteTolerance < 0)
      {
        throw new ArgumentOutOfRangeException(nameof(absoluteTolerance), absoluteTolerance, "绝对容差不能为负。");
      }

      return FloatExtension.IsEqualsCore(f, other, relativeTolerance, absoluteTolerance);
    }
  }

  extension(double d)
  {
    /// <summary>判断两个 <see cref="double" /> 值是否在默认容差内相等：<c>|a-b| &lt;= max(1e-12, 1e-12 * max(|a|, |b|))</c>。</summary>
    /// <remarks>NaN 恒不相等；同号无穷大相等；<c>+0</c> 与 <c>-0</c> 相等。</remarks>
    public bool IsEquals(double other) =>
      FloatExtension.IsEqualsCore(d, other, DefaultDoubleRelativeTolerance, DefaultDoubleAbsoluteTolerance);

    /// <summary>使用显式容差判断两个 <see cref="double" /> 值是否相等。</summary>
    /// <param name="other">另一个值。</param>
    /// <param name="relativeTolerance">相对容差，须 &gt;= 0，与 <c>max(|a|, |b|)</c> 相乘。</param>
    /// <param name="absoluteTolerance">绝对容差，须 &gt;= 0，用于接近 0 的量级。</param>
    public bool IsEquals(double other, double relativeTolerance, double absoluteTolerance)
    {
      if (relativeTolerance < 0)
      {
        throw new ArgumentOutOfRangeException(nameof(relativeTolerance), relativeTolerance, "相对容差不能为负。");
      }

      if (absoluteTolerance < 0)
      {
        throw new ArgumentOutOfRangeException(nameof(absoluteTolerance), absoluteTolerance, "绝对容差不能为负。");
      }

      return FloatExtension.IsEqualsCore(d, other, relativeTolerance, absoluteTolerance);
    }
  }

  private static bool IsEqualsCore(float a, float b, float relativeTolerance, float absoluteTolerance)
  {
    if (float.IsNaN(a) || float.IsNaN(b))
    {
      return false;
    }

    if (float.IsInfinity(a) || float.IsInfinity(b))
    {
      return a == b;
    }

    if (a == b)
    {
      return true;
    }

    var difference = Math.Abs(a - b);
    var scale = Math.Max(Math.Abs(a), Math.Abs(b));
    return difference <= Math.Max(absoluteTolerance, relativeTolerance * scale);
  }

  private static bool IsEqualsCore(double a, double b, double relativeTolerance, double absoluteTolerance)
  {
    if (double.IsNaN(a) || double.IsNaN(b))
    {
      return false;
    }

    if (double.IsInfinity(a) || double.IsInfinity(b))
    {
      return a == b;
    }

    if (a == b)
    {
      return true;
    }

    var difference = Math.Abs(a - b);
    var scale = Math.Max(Math.Abs(a), Math.Abs(b));
    return difference <= Math.Max(absoluteTolerance, relativeTolerance * scale);
  }
}
