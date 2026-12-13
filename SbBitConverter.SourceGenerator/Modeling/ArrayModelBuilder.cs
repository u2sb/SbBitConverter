using System.Threading;
using System.Linq;
using SbBitConverter.SourceGenerator.Emitting;
using Microsoft.CodeAnalysis;
using static SbBitConverter.SourceGenerator.ConstTable;

namespace SbBitConverter.SourceGenerator.Modeling;

/// <summary>把 <c>[SbBitConverterArray]</c> 标注的结构体符号转换为 <see cref="ArrayModel" />。</summary>
/// <remarks>
/// 只做解析特性、交给共享 <see cref="ContainerValidator" />、组 model；形状与尺寸校验都在 <see cref="ValidationRules" />，两条管线共用同一张规则表。
/// </remarks>
internal static class ArrayModelBuilder
{
  /// <summary>构造模型与诊断。</summary>
  public static BuildResult<ArrayModel> TryBuild(
    INamedTypeSymbol symbol,
    AttributeData? attribute,
    CancellationToken cancellationToken)
  {
    if (attribute is null)
    {
      return BuildResult<ArrayModel>.From(null);
    }

    var location = symbol.Locations.FirstOrDefault();

    // 运行时库的 [SbBitConverterArray] 构造参数固定为 (Type, int Length, mode)；
    // 缺参数只可能来自畸形输入，用 004 报出而不是静默空转。
    if (attribute.GetElementTypeConstructorArgument(0) is not { } elementType
        || attribute.ConstructorArguments.Length < 3
        || attribute.ConstructorArguments[1].Value is not int length
        || attribute.ConstructorArguments[2].Value is not int mode)
    {
      return BuildResult<ArrayModel>.From(null, DiagnosticInfo.Create(
        DiagnosticDescriptors.ArrayLengthInvalid,
        location,
        symbol.Name,
        "特性缺少必需参数（元素类型 / Length / 编码模式）"));
    }

    // ElementSize：0 表示未指定（自动推断）；仅显式负数非法
    var declaredElementSize = attribute.GetIntNamedArgument(ElementSizeArgumentName);
    var generateExtendedApi = attribute.GetAttributeNamedArguments<bool?>(GenerateExtendedApiArgumentName) ?? false;

    var shape = ContainerShape.Inspect(symbol);
    var contract = new ArrayLayoutContract(Utils.SizeStateOf(elementType));
    var context = new ValidationContext(
      symbol,
      PipelineKind.Array,
      shape,
      contract,
      elementType,
      SymbolName.Type(elementType),
      declaredElementSize,
      length,
      mode,
      generateExtendedApi,
      cancellationToken);

    var result = ContainerValidator.Validate(context);
    if (result.Suppressed)
    {
      return BuildResult<ArrayModel>.From(null, result.Diagnostics.ToArray());
    }

    // 通过校验后 resolved 必为正：006/007/008 已挡住不可解析的尺寸。
    var model = new ArrayModel(
      HintNameBuilder.Build(shape.NamespaceName, symbol.Name, ArrayHintSuffix),
      shape.StructName,
      shape.NamespaceName,
      shape.IsGlobalNamespace,
      context.ElementTypeName,
      context.ResolvedElementSize,
      length,
      mode,
      shape.HasStructLayoutAttribute,
      shape.IsReadonlyStruct,
      Utils.IsKnownUnmanagedType(elementType),
      generateExtendedApi,
      contract.InferredElementSize.Channel == SizeChannel.PlatformPointer,
      shape.TypeLocation,
      shape.IsRecordStruct,
      contract.InferredElementSize.Channel == SizeChannel.UnsafeSizeOf
        ? TypeSizedAccessResolver.Resolve(elementType)
        : TypeSizedAccess.InstanceReadFromBytes);

    return BuildResult<ArrayModel>.From(model, result.Diagnostics.ToArray());
  }
}
