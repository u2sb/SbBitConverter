using System;
using Sb.Extensions.System;

namespace SbBitConverter.Attributes;

/// <summary>
/// </summary>
[AttributeUsage(AttributeTargets.Struct)]
public class SbBitConverterStructAttribute : Attribute
{
  /// <summary>
  /// </summary>
  /// <param name="mode"></param>
  public SbBitConverterStructAttribute(BigAndSmallEndianEncodingMode mode = BigAndSmallEndianEncodingMode.DCBA)
  {
    BigAndSmallEndianEncodingMode = mode;
  }

  /// <summary>
  ///   编码方式
  /// </summary>
  public BigAndSmallEndianEncodingMode BigAndSmallEndianEncodingMode { get; }

  /// <summary>
  ///   是否生成扩展 API（TryRead / TryWriteTo / ToPooledBytes / View 只读视图），默认不生成
  /// </summary>
  public bool GenerateExtendedApi { get; set; }
}