using System.Threading;
using System.Linq;
using SbBitConverter.SourceGenerator.Emitting;
using Microsoft.CodeAnalysis;
using static SbBitConverter.SourceGenerator.ConstTable;

namespace SbBitConverter.SourceGenerator.Modeling;

/// <summary>把 <c>[SbBitConverterStruct]</c> 标注的结构体符号转换为 <see cref="StructModel" />。</summary>
/// <remarks>字段遍历与形状、尺寸校验分别落在 <see cref="StructLayoutContract" /> 与 <see cref="ContainerValidator" />，该类型只负责组装。</remarks>
internal static class StructModelBuilder
{
  /// <summary>构造模型与诊断。</summary>
  public static BuildResult<StructModel> TryBuild(
    INamedTypeSymbol symbol,
    AttributeData? attribute,
    CancellationToken cancellationToken)
  {
    if (attribute is null)
    {
      return BuildResult<StructModel>.From(null);
    }

    var shape = ContainerShape.Inspect(symbol);
    var contract = StructLayoutContract.Build(symbol, cancellationToken);
    var encodingMode = attribute.GetIntConstructorArgument(0);
    var generateExtendedApi = attribute.GetAttributeNamedArguments<bool?>(GenerateExtendedApiArgumentName) ?? false;

    var context = new ValidationContext(
      symbol,
      PipelineKind.Struct,
      shape,
      contract,
      elementType: null,
      elementTypeName: string.Empty,
      declaredElementSize: 0,
      length: 0,
      mode: encodingMode,
      generateExtendedApi: generateExtendedApi,
      cancellationToken: cancellationToken);

    var result = ContainerValidator.Validate(context);
    if (result.Suppressed)
    {
      return BuildResult<StructModel>.From(null, result.Diagnostics.ToArray());
    }

    var model = new StructModel(
      HintNameBuilder.Build(shape.NamespaceName, symbol.Name, StructHintSuffix),
      shape.StructName,
      shape.NamespaceName,
      shape.IsGlobalNamespace,
      encodingMode,
      contract.Fields,
      generateExtendedApi,
      shape.IsReadonlyStruct,
      shape.IsRecordStruct,
      context.UsesPointerWidth,
      shape.TypeLocation);

    return BuildResult<StructModel>.From(model, result.Diagnostics.ToArray());
  }
}
