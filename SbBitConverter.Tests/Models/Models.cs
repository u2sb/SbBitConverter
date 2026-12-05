using System.Runtime.InteropServices;
using SbBitConverter.Attributes;
using Sb.Extensions.System;

namespace SbBitConverter.Tests.Models;

// SbBitConverterArray — 基础类型数组

[SbBitConverterArray(typeof(byte), 16)]
public partial struct Byte16
{
}

[SbBitConverterArray(typeof(sbyte), 8)]
public partial struct SByte8
{
}

[SbBitConverterArray(typeof(bool), 8)]
public partial struct Bool8
{
}

[SbBitConverterArray(typeof(short), 6, BigAndSmallEndianEncodingMode.BADC)]
public partial struct Short6
{
}

[SbBitConverterArray(typeof(ushort), 4, GenerateExtendedApi = true)]
public readonly partial struct UShort4
{
}

[SbBitConverterArray(typeof(int), 4, GenerateExtendedApi = true)]
public partial struct Int4
{
}

[SbBitConverterArray(typeof(uint), 8)]
public partial struct UInt8
{
}

[SbBitConverterArray(typeof(long), 4)]
public partial struct Long4
{
}

[SbBitConverterArray(typeof(ulong), 4)]
public partial struct ULong4
{
}

[SbBitConverterArray(typeof(float), 3, BigAndSmallEndianEncodingMode.ABCD)]
public partial struct Float3
{
}

[SbBitConverterArray(typeof(double), 2, BigAndSmallEndianEncodingMode.ABCD)]
public partial struct Double2
{
}

[SbBitConverterArray(typeof(char), 8)]
public partial struct Char8
{
}

// SbBitConverterArray — 不同长度

[SbBitConverterArray(typeof(int), 1)]
public partial struct Int1
{
}

[SbBitConverterArray(typeof(int), 2)]
public partial struct Int2
{
}

[SbBitConverterArray(typeof(int), 32)]
public partial struct Int32Arr
{
}

[SbBitConverterArray(typeof(int), 128)]
public partial struct Int128Arr
{
}

[SbBitConverterArray(typeof(int), 256, GenerateExtendedApi = true)]
public partial struct Int256
{
}

[SbBitConverterArray(typeof(byte), 64)]
public partial struct Byte64
{
}

// SbBitConverterArray — 全部编码模式

[SbBitConverterArray(typeof(int), 4)]
public partial struct Int4DCBA
{
}

[SbBitConverterArray(typeof(int), 4, BigAndSmallEndianEncodingMode.ABCD)]
public partial struct Int4ABCD
{
}

[SbBitConverterArray(typeof(int), 4, BigAndSmallEndianEncodingMode.BADC)]
public partial struct Int4BADC
{
}

[SbBitConverterArray(typeof(int), 4, BigAndSmallEndianEncodingMode.CDAB)]
public partial struct Int4CDAB
{
}

// SbBitConverterArray — 自定义元素大小

[SbBitConverterArray(typeof(int), 8, ElementSize = 4)]
public partial struct Int8CustomSize
{
}

// SbBitConverterArray — 用户已有 StructLayout

[StructLayout(LayoutKind.Explicit, Pack = 4, Size = 16)]
[SbBitConverterArray(typeof(int), 4)]
public partial struct Int4WithLayout
{
}

// SbBitConverterArray — 大数组加 readonly

[SbBitConverterArray(typeof(long), 64)]
public partial struct Long64
{
}

[SbBitConverterArray(typeof(double), 64)]
public readonly partial struct Double64
{
}

// SbBitConverterStruct — 基础用法

[SbBitConverterStruct(GenerateExtendedApi = true)]
[StructLayout(LayoutKind.Explicit)]
public partial struct MixedStruct
{
  [FieldOffset(0)] public byte B;
  [FieldOffset(1)] public bool Flag;
  [FieldOffset(2)] public short S;
  [FieldOffset(4)] public int I;
}

[SbBitConverterStruct(BigAndSmallEndianEncodingMode.ABCD)]
[StructLayout(LayoutKind.Explicit)]
public partial struct MixedStructABCD
{
  [FieldOffset(0)] public short S1;
  [FieldOffset(2)] public short S2;
  [FieldOffset(4)] public int I;
}

// SbBitConverterStruct — 嵌套

[SbBitConverterStruct(GenerateExtendedApi = true)]
[StructLayout(LayoutKind.Explicit)]
public partial struct MyStruct
{
  [FieldOffset(0)] public Float3 Float3; // 12 bytes, offsets 0-11
  [FieldOffset(12)] public float F1; // 4 bytes, offset 12-15
}

[SbBitConverterArray(typeof(MyStruct), 3, BigAndSmallEndianEncodingMode.ABCD, ElementSize = 16)]
public readonly partial struct MyStructArray3
{
}

// SbBitConverterStruct — 属性字段

[SbBitConverterStruct]
[StructLayout(LayoutKind.Explicit)]
public partial struct PropertyStruct
{
  [field: FieldOffset(0)] public int Value { get; set; }

  [field: FieldOffset(4)] public float Factor { get; set; }
}

// SbBitConverterStruct — 同类型多字段

[SbBitConverterStruct]
[StructLayout(LayoutKind.Explicit)]
public partial struct MultiFieldStruct
{
  [FieldOffset(0)] public byte B0;
  [FieldOffset(1)] public byte B1;
  [FieldOffset(2)] public byte B2;
  [FieldOffset(3)] public byte B3;
  [FieldOffset(4)] public int I;
}

// 枚举类型

public enum TestByteEnum : byte
{
  A = 0,
  B = 1,
  C = 2
}

public enum TestSByteEnum : sbyte
{
  A = 0,
  B = 1
}

public enum TestShortEnum : short
{
  A = 0,
  B = 1
}

public enum TestUShortEnum : ushort
{
  A = 0,
  B = 1
}

public enum TestIntEnum
{
  A = 0,
  B = 1,
  C = 2
}

public enum TestUIntEnum : uint
{
  A = 0,
  B = 1
}

public enum TestLongEnum : long
{
  A = 0,
  B = 1
}

public enum TestULongEnum : ulong
{
  A = 0,
  B = 1
}

[SbBitConverterArray(typeof(TestByteEnum), 4)]
public partial struct EnumByte4
{
}

[SbBitConverterArray(typeof(TestIntEnum), 4)]
public partial struct EnumInt4
{
}

[SbBitConverterArray(typeof(TestLongEnum), 2)]
public partial struct EnumLong2
{
}

[SbBitConverterStruct]
[StructLayout(LayoutKind.Explicit)]
public partial struct EnumMixedStruct
{
  [FieldOffset(0)] public TestByteEnum E1;
  [FieldOffset(1)] public TestIntEnum E2;
  [FieldOffset(5)] public TestLongEnum E3;
}
