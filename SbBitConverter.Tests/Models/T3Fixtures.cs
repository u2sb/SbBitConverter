using System.Runtime.InteropServices;
using SbBitConverter.Attributes;
using Sb.Extensions.System;

namespace SbBitConverter.Tests.Models;

/// <summary>自定义元素等价性夹具。</summary>
/// <remarks>两种绑定形态：已标注 <c>[SbBitConverterStruct]</c> 的元素自带逐字段 <c>ReadFromBytes</c> / <c>WriteTo</c>，未标注的普通 unmanaged 结构体读写两侧都落到运行库泛型扩展；两种形态的读写通路必须对称，否则容器在非本机模式下会静默产出错字节。</remarks>
[StructLayout(LayoutKind.Explicit)]
public struct PlainElem
{
  [FieldOffset(0)] public int A;
  [FieldOffset(4)] public int B;
}

/// <summary>未标注元素的自定义元素容器：<c>ElementSize = sizeof(PlainElem) = 8</c>。</summary>
/// <remarks>
///   刻意避开 ElementSize 与元素实际尺寸不一致这条缺陷。
///   PlainElem 是未标注容器的多字段复合类型（SBBIT0016 提示整块变换风险），
///   本夹具刻意保留该形态以覆盖泛型扩展路径的等价性，故局部关闭诊断。
/// </remarks>
#pragma warning disable SBBIT0016
[SbBitConverterArray(typeof(PlainElem), 2, BigAndSmallEndianEncodingMode.ABCD, ElementSize = 8)]
public partial struct PlainElemArray2
{
}

/// <summary>ElementSize（4）与元素实际尺寸（8）不一致：生成器放行，由生成代码的运行期守卫兜底。</summary>
[SbBitConverterArray(typeof(PlainElem), 2, BigAndSmallEndianEncodingMode.ABCD, ElementSize = 4)]
public partial struct PlainElemArray2SizeMismatch
{
}
#pragma warning restore SBBIT0016

/// <summary>readonly 数组容器：无 ReadFromBytes，用作结构体字段时读取必须走元素构造器。</summary>
[SbBitConverterArray(typeof(ushort), 4, BigAndSmallEndianEncodingMode.ABCD)]
public readonly partial struct RoUShort4Abcd
{
}

/// <summary>以 readonly 数组容器为字段的结构体容器：验证读取不落到泛型扩展的整块变换。</summary>
[SbBitConverterStruct]
[StructLayout(LayoutKind.Explicit, Size = 8)]
public partial struct OuterWithRoContainer
{
  [FieldOffset(0)] public RoUShort4Abcd Inner;
}

/// <summary>已标注元素加扩展 API 的容器，覆盖 <c>View.Set</c> / <c>View.CopyTo</c> 两条写站点。</summary>
[SbBitConverterArray(typeof(MyStruct), 3, BigAndSmallEndianEncodingMode.ABCD, ElementSize = 16, GenerateExtendedApi = true)]
public partial struct MyStructArray3Ext
{
}
