using Sb.Extensions.System;

namespace SbBitConverter.Tests.Tests;

/// <summary>验证 <see cref="FloatExtension" /> 的相对与绝对双阈值比较以及 NaN/Inf 特判。</summary>
/// <remarks>容差不能使用 <see cref="float.Epsilon" />（最小非正规数），否则等价于精确相等，1 ulp 差异即判不等。</remarks>
public class FloatExtensionFixTests
{
  [Fact]
  public void Float_OneUlpDifference_IsConsideredEqual()
  {
    var value = 0.3f;
    var next = MathF.BitIncrement(value);

    Assert.NotEqual(value, next);          // 确认确实是相邻可表示值（1 ulp）
    Assert.True(value.IsEquals(next));     // 1 ulp 差异在容差内，判为相等。
    Assert.True(next.IsEquals(value));     // 对称
  }

  [Fact]
  public void Float_LargeMagnitude_UsesRelativeTolerance()
  {
    // 相对容差 1e-6 × 2e6 约为 2，大于差值 1，判为相等。
    Assert.True(2_000_000f.IsEquals(2_000_001f));
  }

  [Fact]
  public void Float_NearZero_UsesAbsoluteTolerance()
  {
    Assert.True(0f.IsEquals(5e-7f));       // 差值 5e-7 小于绝对容差，判为相等。
    Assert.True(5e-7f.IsEquals(0f));
  }

  [Fact]
  public void Float_DocumentedExample_StillTrue()
  {
    // 0.1f+0.2f 与 0.3f 位模式相同。
    Assert.True((0.1f + 0.2f).IsEquals(0.3f));
  }

  [Fact]
  public void Float_FarApart_IsNotEqual()
  {
    Assert.False(1f.IsEquals(2f));
    Assert.False(1f.IsEquals(1.00001f));   // diff 1e-5 > 1e-6 绝对容差
  }

  [Fact]
  public void Float_NaN_IsNeverEqual()
  {
    Assert.False(float.NaN.IsEquals(float.NaN));
    Assert.False(float.NaN.IsEquals(0f));
    Assert.False(0f.IsEquals(float.NaN));
  }

  [Fact]
  public void Float_Infinity_SameSignEqual_OtherwiseNot()
  {
    Assert.True(float.PositiveInfinity.IsEquals(float.PositiveInfinity));
    Assert.True(float.NegativeInfinity.IsEquals(float.NegativeInfinity));
    Assert.False(float.PositiveInfinity.IsEquals(float.NegativeInfinity));
    Assert.False(float.PositiveInfinity.IsEquals(float.MaxValue));
    Assert.False(float.MaxValue.IsEquals(float.PositiveInfinity));
  }

  [Fact]
  public void Float_SignedZero_IsEqual()
  {
    const float positiveZero = 0f;
    const float negativeZero = -0f;

    Assert.True(positiveZero.IsEquals(negativeZero));
    Assert.True(negativeZero.IsEquals(positiveZero));
  }

  [Fact]
  public void Float_ExplicitToleranceOverload_ControlsResult()
  {
    Assert.False(1f.IsEquals(1.000002f, relativeTolerance: 0f, absoluteTolerance: 0f));
    Assert.True(1f.IsEquals(1.000002f, relativeTolerance: 0f, absoluteTolerance: 1e-5f));
    Assert.True(1f.IsEquals(1.000002f, relativeTolerance: 1e-5f, absoluteTolerance: 0f));
  }

  [Fact]
  public void Float_NegativeTolerance_Throws()
  {
    Assert.Throws<ArgumentOutOfRangeException>(
      () => 1f.IsEquals(1f, relativeTolerance: -1f, absoluteTolerance: 0f));
    Assert.Throws<ArgumentOutOfRangeException>(
      () => 1f.IsEquals(1f, relativeTolerance: 0f, absoluteTolerance: -1f));
  }

  [Fact]
  public void Double_RelativeTolerance_IsClose()
  {
    Assert.True(1.0.IsEquals(1.0 + 1e-13));   // 差值 1e-13 在相对容差内，判为相等。
    Assert.False(1.0.IsEquals(1.001));
    Assert.True(1e12.IsEquals(1e12 + 1e-3));  // 相对容差 1e-12*1e12 = 1 > diff
  }

  [Fact]
  public void Double_NaN_And_Infinity()
  {
    Assert.False(double.NaN.IsEquals(double.NaN));
    Assert.False(double.NaN.IsEquals(0d));
    Assert.True(double.PositiveInfinity.IsEquals(double.PositiveInfinity));
    Assert.False(double.PositiveInfinity.IsEquals(double.NegativeInfinity));
    Assert.False(double.PositiveInfinity.IsEquals(double.MaxValue));
  }

  [Fact]
  public void Double_ExplicitToleranceOverload_ControlsResult()
  {
    Assert.False(1.0.IsEquals(1.0 + 1e-13, relativeTolerance: 0d, absoluteTolerance: 0d));
    Assert.True(1.0.IsEquals(1.0 + 1e-13, relativeTolerance: 0d, absoluteTolerance: 1e-12));
  }

  [Fact]
  public void Float_ExistingTestExpectations_StillHold()
  {
    // 与既有 FloatExtensionTests 的兼容：同值、epsilon 增量（舍入为同值）、远离值。
    Assert.True(1.0f.IsEquals(1.0f));
    Assert.True(1.0f.IsEquals(1.0f + float.Epsilon));
    Assert.False(1.0f.IsEquals(2.0f));
    Assert.True(1.0d.IsEquals(1.0d));
    Assert.False(1.0d.IsEquals(100.0d));
  }
}
