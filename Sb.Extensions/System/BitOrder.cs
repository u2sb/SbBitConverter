
#pragma warning disable IDE0130
namespace Sb.Extensions.System;

/// <summary>数值读取时字段位的解释顺序（决定字段第 0 位落在结果的哪一端）。</summary>
/// <remarks>位索引 / <c>CopyBits</c> / <c>WriteBits</c> 恒为 LSB0（与 Modbus 线圈规范一致），本枚举只影响 GetT / GetByte / GetUInt16/32/64 的数值组装。</remarks>
public enum BitOrder
{
  /// <summary>
  ///   字段第 j 位对应结果第 j 位（bit0 = 最低有效位），高位零扩展。默认值。
  /// </summary>
  Lsb0 = 0,

  /// <summary>
  ///   字段第 0 位对应结果第 <c>length-1</c> 位（结果右对齐，高位零扩展）。
  ///   协议字段表按“最高位在前”书写时使用（如 Modbus 寄存器按大端解释）。
  /// </summary>
  Msb0 = 1
}
