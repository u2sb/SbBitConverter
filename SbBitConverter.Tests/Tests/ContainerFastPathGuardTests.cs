using System.Reflection;
using System.Runtime.InteropServices;
using SbBitConverter.Tests.Models;
using SbBitConverter.Attributes;
using Sb.Extensions.System;

namespace SbBitConverter.Tests.Tests;

/// <summary>生成器修复的运行时验证：readonly 容器作字段、元素尺寸守卫与本机快路径的等价性。</summary>
public class ContainerFastPathGuardTests
{
  /// <summary>确定性字节图案。</summary>
  private static byte[] Pattern(int length)
  {
    var buffer = new byte[length];
    for (var i = 0; i < length; i++)
    {
      buffer[i] = (byte)(i * 7 + 3);
    }

    return buffer;
  }

  /// <summary>readonly 数组容器作结构体字段：读取必须逐字段（走元素构造器），不允许整块翻转。</summary>
  [Theory]
  [InlineData(BigAndSmallEndianEncodingMode.DCBA)]
  [InlineData(BigAndSmallEndianEncodingMode.ABCD)]
  [InlineData(BigAndSmallEndianEncodingMode.BADC)]
  [InlineData(BigAndSmallEndianEncodingMode.CDAB)]
  public void Readonly_Container_As_Field_Decodes_Per_Element(BigAndSmallEndianEncodingMode mode)
  {
    // 与独立 readonly 容器解码结果对照
    var wire = Pattern(8);
    var expected = new RoUShort4Abcd(wire, mode);
    var outer = new OuterWithRoContainer(wire, mode);

    for (var i = 0; i < 4; i++)
    {
      Assert.Equal(expected[i], outer.Inner[i]);
    }

    // 回写一致
    Assert.Equal(expected.ToByteArray(mode), outer.ToByteArray(mode));
  }

  /// <summary>ElementSize 与元素实际尺寸不一致时，生成代码的运行期守卫必须抛出，而不是静默越界。</summary>
  [Fact]
  public void ElementSize_Mismatch_Is_Rejected_At_Runtime()
  {
    var wire = Pattern(8);

    var exception = Assert.ThrowsAny<InvalidOperationException>(() => new PlainElemArray2SizeMismatch(wire));
    Assert.Contains("ElementSize", exception.Message, StringComparison.Ordinal);
  }

  /// <summary>连续字段结构体（走整块快路径）四种模式编码解码往返必须逐字节一致。</summary>
  [Theory]
  [InlineData(BigAndSmallEndianEncodingMode.DCBA)]
  [InlineData(BigAndSmallEndianEncodingMode.ABCD)]
  [InlineData(BigAndSmallEndianEncodingMode.BADC)]
  [InlineData(BigAndSmallEndianEncodingMode.CDAB)]
  public void Contiguous_Struct_RoundTrips_In_All_Modes(BigAndSmallEndianEncodingMode mode)
  {
    var wire = Pattern(8);

    var decoded = new MixedStruct(wire, mode);
    Assert.Equal(wire, decoded.ToByteArray(mode));

    decoded.ReadFromBytes(wire, mode);
    Assert.Equal(wire, decoded.ToByteArray(mode));
  }

  /// <summary>ToByteArray(bool) 占位在运行期（反射/动态调用）必须抛 NotSupportedException。</summary>
  [Fact]
  public void ToByteArray_Bool_Stub_Throws_NotSupported()
  {
    var container = new Byte16();
    var method = typeof(Byte16).GetMethod("ToByteArray", [typeof(bool)]);

    Assert.NotNull(method);
    // 反射调用包一层 TargetInvocationException，内层必须是 NotSupportedException
    var exception = Assert.Throws<TargetInvocationException>(() => method!.Invoke(container, [true]));
    Assert.IsType<NotSupportedException>(exception.InnerException);
  }
}
