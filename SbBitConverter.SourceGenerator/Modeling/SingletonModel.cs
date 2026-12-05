namespace SbBitConverter.SourceGenerator.Modeling;

/// <summary><c>[Singleton]</c> 的建模结果：只含可比较的值类型成员。</summary>
/// <remarks>不放 <c>ISymbol</c> / <c>Compilation</c> / <c>Location</c> 等每次编译都会新建的引用，否则增量缓存永不命中；<c>Lazy</c> 为 <c>false</c> 时由 holder 静态字段直接持有实例。</remarks>
internal sealed record SingletonModel(
  string HintName,
  string TypeName,
  string QualifiedTypeName,
  string NamespaceName,
  bool IsGlobalNamespace,
  bool Lazy,
  bool GenerateLocks,
  bool IsSealed);
