using System;
using System.Linq;
using SbBitConverter.SourceGenerator.Modeling;
using Microsoft.CodeAnalysis;

namespace SbBitConverter.SourceGenerator;

/// <summary>平台信息投影：只含值类型，可安全作为 Combine 的增量输入。</summary>
/// <param name="PointerSize">目标平台指针宽度（4/8）。</param>
/// <param name="IsAnyCpu">是否为 <c>AnyCpu</c>（产物若不显式指定尺寸会随宿主位数变化）。</param>
internal readonly record struct PlatformInfo(int PointerSize, bool IsAnyCpu);

internal static class Utils
{
  /// <summary>按符号推断元素或字段尺寸的三态。</summary>
  /// <remarks>
  ///   不接收 <see cref="Compilation" />（会污染增量缓存）；<c>IntPtr</c> / <c>UIntPtr</c> 返回 <see cref="SizeChannel.PlatformPointer" />。
  ///   自定义 unmanaged struct 返回 <see cref="SizeChannel.UnsafeSizeOf" />。
  /// </remarks>
  public static SizeState SizeStateOf(ITypeSymbol typeSymbol)
  {
    switch (typeSymbol.TypeKind)
    {
      case TypeKind.Enum:
        return GetEnumSize(typeSymbol) is { } enumSize
          ? SizeState.Known(enumSize)
          : SizeState.Rejected("枚举的底层类型尺寸无法确定");

      case TypeKind.Struct:
        // Nullable<T> 不满足 `where T : unmanaged`（等价于 `struct`，排除可空值类型）：
        // 直接发射会得到 CS8377，因此归入尺寸三态的 Unsupported。
        if (typeSymbol is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T })
        {
          return SizeState.Rejected("Nullable<T> 是 Nullable 值类型，不满足 unmanaged 约束（CS8377）");
        }

        switch (typeSymbol.SpecialType)
        {
          // 1 字节
          case SpecialType.System_Byte:
          case SpecialType.System_SByte:
          case SpecialType.System_Boolean:
            return SizeState.Known(1);

          // 2 字节
          case SpecialType.System_Int16:
          case SpecialType.System_UInt16:
          case SpecialType.System_Char:
            return SizeState.Known(2);

          // 4 字节
          case SpecialType.System_Int32:
          case SpecialType.System_UInt32:
          case SpecialType.System_Single:
            return SizeState.Known(4);

          // 8 字节
          case SpecialType.System_Int64:
          case SpecialType.System_UInt64:
          case SpecialType.System_Double:
            return SizeState.Known(8);

          // 平台相关：运行期求值，不烘焙宿主位数
          case SpecialType.System_IntPtr:
          case SpecialType.System_UIntPtr:
            return SizeState.Pointer();

          case SpecialType.System_Decimal:
            return SizeState.Known(16);

          default:
            if (typeSymbol.IsRefLikeType)
            {
              return SizeState.Rejected("ref struct 不能作为定长容器元素或字段");
            }

            return typeSymbol.IsUnmanagedType
              ? SizeState.TypeSize()
              : SizeState.Rejected("类型不是 unmanaged 值类型");
        }

      case TypeKind.Pointer:
      case TypeKind.FunctionPointer:
        return SizeState.Rejected("指针/函数指针类型不能参与定长布局");

      case TypeKind.Array:
      case TypeKind.Dynamic:
        return SizeState.Rejected("引用类型/数组不能参与定长布局");

      case TypeKind.TypeParameter:
        return SizeState.Rejected("泛型类型参数不能参与定长布局");

      default:
        return SizeState.Rejected("类型不是 unmanaged 值类型");
    }
  }

  private static int? GetEnumSize(ITypeSymbol typeSymbol)
  {
    if (typeSymbol is not INamedTypeSymbol { EnumUnderlyingType: { } underlyingType })
    {
      return null;
    }

    return underlyingType.SpecialType switch
    {
      SpecialType.System_Byte or SpecialType.System_SByte => 1,
      SpecialType.System_Int16 or SpecialType.System_UInt16 => 2,
      SpecialType.System_Int32 or SpecialType.System_UInt32 => 4,
      SpecialType.System_Int64 or SpecialType.System_UInt64 => 8,
      _ => null
    };
  }

  /// <summary>获取平台信息（指针宽度与是否 AnyCpu）。</summary>
  /// <remarks>调用方应从 <c>context.CompilationProvider.Select(c =&gt; Utils.GetPlatformInfo(c.Options.Platform))</c> 投影出 <see cref="PlatformInfo" />，而不是把 <see cref="Compilation" /> 传进模型。</remarks>
  public static PlatformInfo GetPlatformInfo(Platform platform)
    => new(GetPointerSize(platform), platform is Platform.AnyCpu or Platform.AnyCpu32BitPreferred);

  /// <summary>
  ///   获取指针类型尺寸。语义与原实现一致：未识别的平台退回宿主进程的 <see cref="IntPtr.Size" />。
  /// </summary>
  public static int GetPointerSize(Platform platform)
  {
    return platform switch
    {
      Platform.X86 => 4,
      Platform.Arm => 4,
      Platform.X64 => 8,
      Platform.Arm64 => 8,
      Platform.AnyCpu32BitPreferred => 4,
      _ => IntPtr.Size
    };
  }

  /// <summary>判断是否为已知大小、走批量路径的内置 unmanaged 类型。</summary>
  /// <remarks>刻意不含 <c>decimal</c>：它继续走逐元素路径，保持字节序语义与 SBBIT0005 文案；该布尔只决定发射分支，不参与能否生成的判定。</remarks>
  public static bool IsKnownUnmanagedType(ITypeSymbol typeSymbol)
  {
    if (typeSymbol.TypeKind == TypeKind.Enum)
    {
      return true;
    }

    return typeSymbol.SpecialType switch
    {
      SpecialType.System_Byte or SpecialType.System_SByte or SpecialType.System_Boolean
        or SpecialType.System_Int16 or SpecialType.System_UInt16 or SpecialType.System_Char
        or SpecialType.System_Int32 or SpecialType.System_UInt32 or SpecialType.System_Single
        or SpecialType.System_Int64 or SpecialType.System_UInt64 or SpecialType.System_Double
        or SpecialType.System_IntPtr or SpecialType.System_UIntPtr => true,
      _ => false
    };
  }
}
