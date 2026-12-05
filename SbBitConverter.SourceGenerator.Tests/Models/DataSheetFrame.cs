using System.Runtime.InteropServices;
using SbBitConverter.Attributes;
using Sb.Extensions.System;

namespace SbBitConverter.SourceGenerator.Tests.Models.DataSheet;

// Data Sheet 推送（10014~10016 二进制 / 10004~10006 JSON）的帧布局。
// 依据厂家《控制通信协议接口》5.1 包头 / 5.2 JSON 内容 / 5.3 二进制字段表。
// 帧头 12 字节 = Magic 'LTBR' + 总长 + 净数据长度；净数据小端、double、4 字节对齐。
// 协议结构体均为显式布局（LayoutKind.Explicit + FieldOffset），数组字段用 [SbBitConverterArray] 生成定长容器。
// 5.3 字段表按通用 10 轴规格，本机 6 关节，与字段表的差异如下：
//   Actual_Position：表 10×double，实际 12（6 关节 + 6 迪卡尔）；
//   关节电流 / 速度 / 加速度、nAxisStatus、nAxisErrorCode、joint_temperature、joint_Voltage：表 10，实际 6；
//   BrakeState：表 10，实际 8 槽（6 轴 + 2 残留）；
//   BoxCI/CO/DI/DO：表 8×uint16（16 字节），实际 8 点 × 4 字节 = 32 字节；
//   模拟量顺序：表 Mode0,Out0,In0,Mode1,Out1,In1，实际 Mode0,Mode1,Out0,Out1,In0,In1；
//   10 元素数组的第 7~10 槽对 6 关节机型没有数据。

// ── 数组字段的定长容器（由 SbBitConverterArray 源生成器生成显式布局的定长成员；默认 DCBA = 小端）──

/// <summary>6 个 <see cref="double" />（48 字节）的定长容器。</summary>
[SbBitConverterArray(typeof(double), 6)]
public partial struct Double6
{
}

/// <summary>12 个 <see cref="double" />（96 字节）的定长容器。</summary>
[SbBitConverterArray(typeof(double), 12, GenerateExtendedApi = true)]
public partial struct Double12
{
}

/// <summary>8 个 <see cref="uint" />（32 字节）的定长容器（电箱 IO 8 点，每点 4 字节）。</summary>
[SbBitConverterArray(typeof(uint), 8)]
public partial struct UInt8
{
}

/// <summary>6 个 <see cref="int" />（24 字节）的定长容器。</summary>
[SbBitConverterArray(typeof(int), 6)]
public partial struct Int6
{
}

/// <summary>8 个 <see cref="int" />（32 字节）的定长容器（抱闸状态按 8 槽传输，6 轴只用前 6 个）。</summary>
[SbBitConverterArray(typeof(int), 8)]
public partial struct Int8
{
}

/// <summary>4 个 <see cref="int" />（16 字节）的定长容器（末端数字 IO）。</summary>
[SbBitConverterArray(typeof(int), 4)]
public partial struct Int4
{
}

/// <summary>4 个 <see cref="byte" />（4 字节）的定长容器（padding 预留对齐字节）。</summary>
[SbBitConverterArray(typeof(byte), 4)]
public partial struct Byte4
{
}

/// <summary>DataSheet 帧头（12 字节，4 字节对齐，显式布局）。</summary>
/// <remarks>对应协议 5.1 的 <c>Magicnumber</c>（4）+ 总长（4）+ 净数据长度（4）。<see cref="Magic" /> 按 <see cref="int" /> 存放：<c>"LTBR"</c> 在小端序下读成 0x5242544C。</remarks>
[StructLayout(LayoutKind.Explicit, Pack = 4, Size = 12)]
public struct DataSheetHeader
{
  /// <summary>帧头（DataSheet 包头）的固定字节数：Magicnumber 4 + 总长 4 + 净数据长度 4 = 12。</summary>
  public const int Size = 12;

  /// <summary><c>"LTBR"</c> 按小端序读成的 <see cref="int" /> 值（0x5242544C）。</summary>
  public const int MagicValue = 0x5242544C;

  /// <summary>帧头标识 Magicnumber，按字符流识别固定为 <c>"LTBR"</c>（小端 int = 0x5242544C）。</summary>
  [FieldOffset(0)] public int Magic;

  /// <summary>总长：本包所有字段的长度之和（帧头 + 净数据）。</summary>
  [FieldOffset(4)] public uint TotalLength;

  /// <summary>净数据长度：二进制包为净数据字节数；JSON 包为 JSON 字符串的字节数。</summary>
  [FieldOffset(8)] public uint PayloadLength;

  /// <summary>Magicnumber、总长、净数据长度是否都符合本协议。</summary>
  public readonly bool IsValid =>
    Magic == MagicValue &&
    TotalLength == DataSheetFrameReader.FrameSize &&
    PayloadLength == DataSheetFrameReader.PayloadSize;
}

/// <summary>二进制 DataSheet 的净数据（944 字节，小端、4 字节对齐、显式布局）。</summary>
/// <remarks>
///   字段名、顺序、类型按协议 5.3 字段表，尺寸按本机 6 关节机型，与字段表的差异见文件头注释。
///   模拟量通道顺序为 Mode0、Mode1、Out0、Out1、In0、In1，与字段表不同。
///   纯值类型（blittable），可直接由净数据字节重解释。
/// </remarks>
[StructLayout(LayoutKind.Explicit, Pack = 4, Size = 944)]
public struct DataSheetFrame
{
  /// <summary>本机轴数：与轴相关的数组只用前这么多个，其余槽位本机没有数据。</summary>
  public const int AxisCount = 6;

  /// <summary>★ Actual_Position：前 6 个 = 关节位置 [°]，后 6 个 = 当前用户坐标和工具坐标下的迪卡尔坐标位置。</summary>
  [FieldOffset(0)] public Double12 Actual_Position;

  /// <summary>★ Actual_PCS_TCP：当前工具坐标下的迪卡尔坐标位置 [mm/°]。</summary>
  [FieldOffset(96)] public Double6 Actual_PCS_TCP;

  /// <summary>Actual_PCS_Base：基于基座坐标系下的迪卡尔坐标位置（本机 Z≈846.6mm）。</summary>
  [FieldOffset(144)] public Double6 Actual_PCS_Base;

  /// <summary>Actual_PCS_Tool：Tool 坐标系下的迪卡尔坐标位置（该机型/版本未写入，读数为 0）。</summary>
  [FieldOffset(192)] public Double6 Actual_PCS_Tool;

  /// <summary>Actual_Joint_Current：当前实际关节运行电流 [A]。</summary>
  [FieldOffset(240)] public Double6 Actual_Joint_Current;

  /// <summary>Actual_Joint_Velocity：实际关节速度 [°/s]。</summary>
  [FieldOffset(288)] public Double6 Actual_Joint_Velocity;

  /// <summary>Actual_Joint_Acceleration：实际关节加速度 [°/s²]。</summary>
  [FieldOffset(336)] public Double6 Actual_Joint_Acceleration;

  /// <summary>Actual_Override：速度比，范围 [0,1]。</summary>
  [FieldOffset(384)] public double Actual_Override;

  /// <summary>BoxCI：电箱可配置输入电平状态（8 点 × 4 字节）。</summary>
  [FieldOffset(392)] public UInt8 BoxCI;

  /// <summary>BoxCO：电箱可配置输出电平状态（8 点 × 4 字节）。</summary>
  [FieldOffset(424)] public UInt8 BoxCO;

  /// <summary>BoxDI：电箱通用输入电平状态（8 点 × 4 字节）。</summary>
  [FieldOffset(456)] public UInt8 BoxDI;

  /// <summary>BoxDO：电箱通用输出电平状态（8 点 × 4 字节）。</summary>
  [FieldOffset(488)] public UInt8 BoxDO;

  /// <summary>Encode：编码器值。</summary>
  [FieldOffset(520)] public int Encode;

  /// <summary>padding：预留位——对齐字节（4 字节）。</summary>
  [FieldOffset(524)] public Byte4 Padding0;

  /// <summary>Conveyor：传送带位置 [mm]。</summary>
  [FieldOffset(528)] public double Conveyor;

  /// <summary>ReadElectricBoxMin：与电箱通讯耗时的最大值。</summary>
  [FieldOffset(536)] public ulong ReadElectricBoxMin;

  /// <summary>ReadElectricBoxMax：与电箱通讯耗时的最小值。</summary>
  [FieldOffset(544)] public ulong ReadElectricBoxMax;

  /// <summary>ReadElectricBoxTime：当前与电箱通讯耗时。</summary>
  [FieldOffset(552)] public ulong ReadElectricBoxTime;

  /// <summary>BoxAnalogOutMode_0：电箱模拟输出通道 0 的模式（1=电压，2=电流，0=关闭通道）。</summary>
  [FieldOffset(560)] public int BoxAnalogOutMode_0;

  /// <summary>BoxAnalogOutMode_1：电箱模拟输出通道 1 的模式。</summary>
  [FieldOffset(564)] public int BoxAnalogOutMode_1;

  /// <summary>BoxAnalogOut_0：电箱模拟输出通道 0 的值。</summary>
  [FieldOffset(568)] public double BoxAnalogOut_0;

  /// <summary>BoxAnalogOut_1：电箱模拟输出通道 1 的值。</summary>
  [FieldOffset(576)] public double BoxAnalogOut_1;

  /// <summary>BoxAnalogIn_0：电箱模拟输入通道 0 的值。</summary>
  [FieldOffset(584)] public double BoxAnalogIn_0;

  /// <summary>BoxAnalogIn_1：电箱模拟输入通道 1 的值。</summary>
  [FieldOffset(592)] public double BoxAnalogIn_1;

  /// <summary>robotState：状态机当前状态值。</summary>
  [FieldOffset(600)] public int robotState;

  /// <summary>★ robotEnabled：使能状态，0 未使能；1 使能。</summary>
  [FieldOffset(604)] public int robotEnabled;

  /// <summary>★ robotPaused：暂停状态，0 未暂停；1 暂停。</summary>
  [FieldOffset(608)] public int robotPaused;

  /// <summary>★ robotMoving：运动状态，0 未运动；1 运动中。</summary>
  [FieldOffset(612)] public int robotMoving;

  /// <summary>★ robotBlendingDone：路点运动状态，0 路点运动中；1 运动完成。</summary>
  [FieldOffset(616)] public int robotBlendingDone;

  /// <summary>★ InPos：到位状态，0 未到位；1 运动到位。</summary>
  [FieldOffset(620)] public int InPos;

  /// <summary>resetSafeSpace：在超出安全空间时，是否运动回到安全空间。</summary>
  [FieldOffset(624)] public int resetSafeSpace;

  /// <summary>Error_AxisID：错误轴号，1~10。</summary>
  [FieldOffset(628)] public int Error_AxisID;

  /// <summary>Error_Code：错误码。</summary>
  [FieldOffset(632)] public int Error_Code;

  /// <summary>BrakeState：抱闸状态（8 槽 × 4 字节；0 抱闸，1 松闸；6 轴只用前 6 个）。</summary>
  [FieldOffset(636)] public Int8 BrakeState;

  /// <summary>nAxisGroupStatus：轴组状态。</summary>
  [FieldOffset(668)] public int nAxisGroupStatus;

  /// <summary>nAxisGroupErrorCode：轴组错误码。</summary>
  [FieldOffset(672)] public int nAxisGroupErrorCode;

  /// <summary>nAxisStatus：轴状态（6 槽 × 4 字节）。</summary>
  [FieldOffset(676)] public Int6 nAxisStatus;

  /// <summary>nAxisErrorCode：每个轴的错误码（6 槽 × 4 字节）。</summary>
  [FieldOffset(700)] public Int6 nAxisErrorCode;

  /// <summary>EndDI：末端数字输入（4 × int）。</summary>
  [FieldOffset(724)] public Int4 EndDI;

  /// <summary>EndDO：末端数字输出（4 × int）。</summary>
  [FieldOffset(740)] public Int4 EndDO;

  /// <summary>EndButton：末端按钮（4 × int，按钮与下标对应）。</summary>
  [FieldOffset(756)] public Int4 EndButton;

  /// <summary>EnableEndBTN：使能末端按钮（二进制帧未写入该字段，恒为残留值；JSON 侧读数为 0）。</summary>
  [FieldOffset(772)] public int EnableEndBTN;

  /// <summary>EndAI0：末端模拟输入 0。</summary>
  [FieldOffset(776)] public double EndAI0;

  /// <summary>EndAI1：末端模拟输入 1。</summary>
  [FieldOffset(784)] public double EndAI1;

  /// <summary>EtherCAT_TotalFrame：与本体通信的总次数。</summary>
  [FieldOffset(792)] public int EtherCAT_TotalFrame;

  /// <summary>EtherCAT_FramesPerSecond：与本体通信频率（约 1000）。</summary>
  [FieldOffset(796)] public int EtherCAT_FramesPerSecond;

  /// <summary>EtherCAT_TotalLostFrame：与本体通信的错误总次数。</summary>
  [FieldOffset(800)] public int EtherCAT_TotalLostFrame;

  /// <summary>EtherCAT_TxErrorFrame：接收本体信息错误次数。</summary>
  [FieldOffset(804)] public int EtherCAT_TxErrorFrame;

  /// <summary>EtherCAT_RxErrorFrame：发送给本体信息错误次数。</summary>
  [FieldOffset(808)] public int EtherCAT_RxErrorFrame;

  /// <summary>padding：预留位——对齐字节（4 字节）。</summary>
  [FieldOffset(812)] public Byte4 Padding1;

  /// <summary>Box48IN_Voltage：48V 电源电压。</summary>
  [FieldOffset(816)] public double Box48IN_Voltage;

  /// <summary>Box48IN_Current：48V 电源电流。</summary>
  [FieldOffset(824)] public double Box48IN_Current;

  /// <summary>Box48OUT_Voltage：48V 供给本体电压。</summary>
  [FieldOffset(832)] public double Box48OUT_Voltage;

  /// <summary>Box48OUT_Current：48V 供给本体电流。</summary>
  [FieldOffset(840)] public double Box48OUT_Current;

  /// <summary>joint_temperature：关节温度 [℃]（6 × double）。</summary>
  [FieldOffset(848)] public Double6 joint_temperature;

  /// <summary>joint_Voltage：关节电压 [V]（6 × double）。</summary>
  [FieldOffset(896)] public Double6 joint_Voltage;
}

/// <summary><see cref="DataSheetFrame" /> 的零转换读取辅助。</summary>
/// <remarks>小端主机（x64 / ARM64）上，网线字节布局与结构体内存布局逐字节一致，显式布局 blittable 值类型重解释安全。</remarks>
public static class DataSheetFrameReader
{
  /// <summary>帧头字节数（= <see cref="DataSheetHeader.Size" /> = 12）。</summary>
  public const int HeaderSize = DataSheetHeader.Size;

  /// <summary>净数据字节数（944）。</summary>
  public const int PayloadSize = 944;

  /// <summary>一帧的固定字节数（= 帧头 + 净数据 = 956）。</summary>
  public const int FrameSize = HeaderSize + PayloadSize;

  /// <summary>判断缓冲开头是否为帧头标识 <c>"LTBR"</c>（按字节比较，不依赖字节序）。</summary>
  /// <param name="frame">任意长度的缓冲。</param>
  /// <returns>开头 4 字节是否为 0x4C,0x54,0x42,0x52。</returns>
  public static bool HasMagic(ReadOnlySpan<byte> frame) =>
    frame.Length >= 4 && frame[0] == 0x4C && frame[1] == 0x54 && frame[2] == 0x42 && frame[3] == 0x52;

  /// <summary>读取帧头（值语义）。</summary>
  /// <param name="frame">长度至少 <see cref="HeaderSize" /> 的缓冲。</param>
  /// <returns>帧头。</returns>
  /// <exception cref="ArgumentException">缓冲不足帧头长度。</exception>
  public static DataSheetHeader ReadHeader(ReadOnlySpan<byte> frame)
  {
    if (frame.Length < HeaderSize)
    {
      throw new ArgumentException($"帧头需要 {HeaderSize} 字节，实际 {frame.Length} 字节。", nameof(frame));
    }

    return MemoryMarshal.Read<DataSheetHeader>(frame);
  }

  /// <summary>把整帧（含 12 字节帧头）直接重解释为 <see cref="DataSheetFrame" />。</summary>
  /// <param name="frame">长度至少 <see cref="FrameSize" /> 的缓冲。</param>
  /// <exception cref="ArgumentException">缓冲不足一帧。</exception>
  public static DataSheetFrame Read(ReadOnlySpan<byte> frame)
  {
    if (frame.Length < FrameSize)
    {
      throw new ArgumentException($"帧至少需要 {FrameSize} 字节，实际 {frame.Length} 字节。", nameof(frame));
    }

    return MemoryMarshal.Read<DataSheetFrame>(frame[HeaderSize..]);
  }

  /// <summary>把净数据（不含帧头）直接重解释为 <see cref="DataSheetFrame" />。</summary>
  /// <param name="payload">长度至少 <see cref="PayloadSize" /> 的缓冲。</param>
  /// <exception cref="ArgumentException">缓冲不足净数据长度。</exception>
  public static DataSheetFrame ReadPayload(ReadOnlySpan<byte> payload)
  {
    if (payload.Length < PayloadSize)
    {
      throw new ArgumentException($"净数据至少需要 {PayloadSize} 字节，实际 {payload.Length} 字节。", nameof(payload));
    }

    return MemoryMarshal.Read<DataSheetFrame>(payload);
  }

  /// <summary>取得对净数据的只读引用（省掉拷贝；调用方须保证缓冲在使用期内有效）。</summary>
  /// <param name="payload">长度恰好为 <see cref="PayloadSize" /> 的净数据缓冲。</param>
  /// <exception cref="ArgumentException">缓冲长度不是净数据长度。</exception>
  public static ref readonly DataSheetFrame AsRef(ReadOnlySpan<byte> payload)
  {
    if (payload.Length != PayloadSize)
    {
      throw new ArgumentException($"净数据缓冲必须正好 {PayloadSize} 字节，实际 {payload.Length} 字节。", nameof(payload));
    }

    return ref MemoryMarshal.GetReference(MemoryMarshal.Cast<byte, DataSheetFrame>(payload));
  }
}
