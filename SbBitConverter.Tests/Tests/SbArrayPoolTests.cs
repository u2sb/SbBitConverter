using Sb.Extensions.System.Buffers;
using Xunit;

namespace SbBitConverter.Tests.Tests;

public class SbArrayPoolTests
{
  [Fact]
  public void Rent_ReturnsArray()
  {
    var arr = SbArrayPool.Rent(100);
    Assert.NotNull(arr);
    Assert.True(arr.Length >= 100);
    SbArrayPool.Return(arr);
  }

  [Fact]
  public void Rent_ZeroLength_ReturnsEmptyArray()
  {
    var arr = SbArrayPool.Rent(0);
    Assert.NotNull(arr);
    Assert.Empty(arr);
  }

  [Fact]
  public void Rent_NegativeLength_ReturnsEmptyArray()
  {
    var arr = SbArrayPool.Rent(-1);
    Assert.NotNull(arr);
    Assert.Empty(arr);
  }

  [Fact]
  public void Return_Null_NoException() => SbArrayPool.Return(null);

  [Fact]
  public void Return_EmptyArray_NoException() => SbArrayPool.Return([]);
}
