using System;
using System.Reflection;
using System.Threading;
using Sb.Extensions.System.Threading;

namespace Sb.Extensions.Singletons;

/// <summary>泛型单例基类，用 <see cref="Lazy{T}" /> 保证线程安全的延迟初始化。</summary>
/// <remarks>派生类须有无参私有或受保护构造函数。</remarks>
/// <typeparam name="T">派生单例类型。</typeparam>
[Obsolete("请迁移到 [Singleton] 源生成器（[Singleton] partial class）；旧 Singleton<T> 基类将在后续主版本移除。", false)]
public abstract class Singleton<T> where T : Singleton<T>
{
  // ReSharper disable once InconsistentNaming
  private static readonly Lazy<T> instance = new(CreateInstance, true);

  /// <summary>
  ///   异步锁，用于保护单例内共享状态
  /// </summary>
  protected AsyncLock AsyncLocker { get; } = new();

#if NET9_0_OR_GREATER
  /// <summary>同步锁，用于保护单例内共享状态（BCL 的 <see cref="global::System.Threading.Lock" />）。</summary>
  protected Lock Locker { get; } = new();
#endif

  /// <summary>
  ///   获取单例实例
  /// </summary>
  public static T Instance => instance.Value;

  private static T CreateInstance()
  {
    try
    {
      return (T)Activator.CreateInstance(typeof(T), true)!;
    }
    catch (MissingMethodException ex)
    {
      throw new InvalidOperationException(
        $"Cannot create instance of '{typeof(T).Name}': No parameterless private/protected constructor found.", ex
      );
    }
    catch (TargetInvocationException ex)
    {
      throw new InvalidOperationException(
        $"Singleton initialization of '{typeof(T).Name}' failed.",
        ex.InnerException
      );
    }
  }
}
