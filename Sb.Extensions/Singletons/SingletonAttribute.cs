using System;
using System.Threading;

namespace Sb.Extensions.Singletons;

/// <summary>标记 <c>partial class</c>，由源生成器补齐单例成员（<c>Instance</c> 与可选的 <c>Locker</c> / <c>AsyncLocker</c>）。</summary>
/// <remarks>生成器在另一分部内直接写 <c>new T()</c>，无反射且不占用继承位；目标须为非泛型、非嵌套、非 static / abstract / record 的 partial class 且有可访问无参构造器，否则产生 SBSNG 诊断。</remarks>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = false)]
public sealed class SingletonAttribute : Attribute
{
  /// <summary>获取或设置是否用 <see cref="Lazy{T}" /> 延迟初始化，默认 <see langword="true" />。</summary>
  /// <remarks>
  ///   <see langword="true" />：首次访问 <c>Instance</c> 时构造（<see cref="LazyThreadSafetyMode.ExecutionAndPublication" />），异常被缓存并重抛同一实例。
  ///   <see langword="false" />：holder 静态字段直接持有实例；构造失败后永久 faulted，后续访问持续抛 <see cref="TypeInitializationException" />。
  /// </remarks>
  public bool Lazy { get; set; } = true;

  /// <summary>获取或设置是否生成 <c>Locker</c> / <c>AsyncLocker</c> 实例属性，默认 <see langword="true" />。</summary>
  /// <remarks>两个锁每实例只分配一次。<c>sealed</c> 类型上生成为 <c>private</c>（避免 CS0628），否则为 <c>protected</c>。</remarks>
  public bool GenerateLocks { get; set; } = true;
}
