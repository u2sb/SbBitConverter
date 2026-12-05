using Sb.Extensions.System;

namespace SbBitConverter.Tests.Tests;

public class FloatExtensionTests
{
  [Fact]
  public void Float_IsEquals_SameValue() => Assert.True(1.0f.IsEquals(1.0f));

  [Fact]
  public void Float_IsEquals_EpsilonDifference() => Assert.True(1.0f.IsEquals(1.0f + float.Epsilon));

  [Fact]
  public void Float_IsEquals_NotEqual() => Assert.False(1.0f.IsEquals(2.0f));

  [Fact]
  public void Double_IsEquals_SameValue() => Assert.True(1.0d.IsEquals(1.0d));

  [Fact]
  public void Double_IsEquals_NotEqual() => Assert.False(1.0d.IsEquals(100.0d));
}
