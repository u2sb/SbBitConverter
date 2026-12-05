using System.Reflection;
using SbBitConverter.Attributes;
using Sb.Extensions.Singletons;

namespace SbBitConverter.Tests.Tests;

/// <summary>验证 <c>[Singleton]</c> 源生成器产物的运行期行为：同一性、并发下至多创建一次、异常缓存语义、holder 静态初始化顺序、<c>Locker</c>/<c>AsyncLocker</c> 可用性。</summary>
/// <remarks>夹具必须是顶层 <c>internal partial</c> 类型，嵌套类型会被 BESTSNG004 拒绝。</remarks>
public class SingletonGeneratedTests
{
  [Fact]
  public void Instance_Returns_Same_Reference()
  {
    var first = GeneratedSealedSingleton.Instance;
    var second = GeneratedSealedSingleton.Instance;

    Assert.Same(first, second);
    Assert.Same(first, GeneratedSealedSingleton.Instance);
  }

  [Fact]
  public void Instance_Is_Created_Exactly_Once_Under_Concurrency()
  {
    const int threadCount = 64;
    var instances = new GeneratedConcurrentSingleton[threadCount];

    Parallel.For(0, threadCount, index => instances[index] = GeneratedConcurrentSingleton.Instance);

    Assert.Equal(1, GeneratedConcurrentSingleton.CreatedCount);
    Assert.All(instances, instance => Assert.Same(instances[0], instance));
  }

  [Fact]
  public void Lazy_Instance_Is_Not_Created_Before_First_Access()
  {
    // 该夹具只被当前测试触碰，静态计数在首次访问 Instance 前必须为 0。
    Assert.Equal(0, GeneratedLazyProbeSingleton.CreatedCount);

    var instance = GeneratedLazyProbeSingleton.Instance;

    Assert.NotNull(instance);
    Assert.Equal(1, GeneratedLazyProbeSingleton.CreatedCount);

    _ = GeneratedLazyProbeSingleton.Instance;
    Assert.Equal(1, GeneratedLazyProbeSingleton.CreatedCount);
  }

  [Fact]
  public void Generated_Locks_Are_Usable_And_Reentrant()
  {
    var instance = GeneratedSealedSingleton.Instance;

    Assert.True(instance.LocksAreUsable());
    Assert.True(instance.Locker_Is_Reentrant());
  }

  [Fact]
  public async Task AsyncLocker_Can_Be_Acquired_And_Released()
  {
    var acquired = await GeneratedSealedSingleton.Instance.AsyncLocker_Is_UsableAsync();

    Assert.True(acquired);
  }

  [Fact]
  public void NonSealed_Type_Exposes_Protected_Locks_To_Derived()
  {
    var probe = new GeneratedProtectedSingletonProbe();

    Assert.True(probe.CanAccessProtectedLocks());
    Assert.Same(GeneratedProtectedSingleton.Instance, GeneratedProtectedSingleton.Instance);
  }

  [Fact]
  public void Lazy_False_Returns_Same_Instance()
  {
    Assert.Same(GeneratedEagerSingleton.Instance, GeneratedEagerSingleton.Instance);
  }

  [Fact]
  public void Lazy_True_Constructor_Failure_Is_Cached_As_Same_Exception_Instance()
  {
    // Lazy(ExecutionAndPublication) 缓存异常，再次访问重抛同一异常实例。
    var first = Assert.Throws<InvalidOperationException>(() => _ = GeneratedThrowingSingleton.Instance);
    var second = Assert.Throws<InvalidOperationException>(() => _ = GeneratedThrowingSingleton.Instance);

    Assert.Same(first, second);
    Assert.Equal("ctor boom", first.Message);
    // 至多执行一次构造器：异常被缓存，不会重试
    Assert.Equal(1, GeneratedThrowingSingleton.CreatedCount);
  }

  [Fact]
  public void Lazy_False_Constructor_Failure_Throws_TypeInitializationException_And_Stays_Faulted()
  {
    // 非 Lazy 模式下 holder 静态初始化失败会抛 TypeInitializationException，且 holder 永久 faulted。
    Assert.Throws<TypeInitializationException>(() => _ = GeneratedFaultedSingleton.Instance);
    Assert.Throws<TypeInitializationException>(() => _ = GeneratedFaultedSingleton.Instance);
  }

  [Fact]
  public void Static_Field_Initializer_Can_Reference_Instance()
  {
    // holder 的作用：用户分部写 `static readonly X Default = X.Instance;` 时不会因初始化顺序踩空
    Assert.NotNull(GeneratedStaticOrderSingleton.Default);
    Assert.Same(GeneratedStaticOrderSingleton.Instance, GeneratedStaticOrderSingleton.Default);
  }

  [Fact]
  public void GenerateLocks_False_Does_Not_Generate_Lock_Properties()
  {
    const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    Assert.Null(typeof(GeneratedNoLockSingleton).GetProperty("Locker", flags));
    Assert.Null(typeof(GeneratedNoLockSingleton).GetProperty("AsyncLocker", flags));

    Assert.Same(GeneratedNoLockSingleton.Instance, GeneratedNoLockSingleton.Instance);
  }
}

// 生成器夹具：必须顶层、partial、非泛型、非嵌套（BESTSNG001~005）。

/// <summary>默认形态：<c>Lazy = true</c> 并生成锁；<c>sealed</c> 时锁成员为 private，仅类内可用。</summary>
[Singleton]
internal sealed partial class GeneratedSealedSingleton
{
  private GeneratedSealedSingleton()
  {
  }

  internal bool LocksAreUsable() => Locker is not null && AsyncLocker is not null;

  internal bool Locker_Is_Reentrant()
  {
    lock (Locker)
    {
      lock (Locker)
      {
        return true;
      }
    }
  }

  internal async Task<bool> AsyncLocker_Is_UsableAsync()
  {
    using (await AsyncLocker.LockAsync())
    {
      return true;
    }
  }
}

/// <summary>并发唯一性夹具：构造器计数，用于证明 <c>Lazy</c> 下至多创建一次。</summary>
[Singleton]
internal sealed partial class GeneratedConcurrentSingleton
{
  private static int _createdCount;

  private GeneratedConcurrentSingleton()
  {
    Interlocked.Increment(ref _createdCount);
  }

  internal static int CreatedCount => Volatile.Read(ref _createdCount);
}

/// <summary>延迟性夹具：首次访问前计数为 0。</summary>
[Singleton]
internal sealed partial class GeneratedLazyProbeSingleton
{
  private static int _createdCount;

  private GeneratedLazyProbeSingleton()
  {
    Interlocked.Increment(ref _createdCount);
  }

  internal static int CreatedCount => Volatile.Read(ref _createdCount);
}

/// <summary>构造器恒抛异常：验证 <c>Lazy</c> 的异常缓存语义。</summary>
[Singleton]
internal sealed partial class GeneratedThrowingSingleton
{
  private static int _createdCount;

  private GeneratedThrowingSingleton()
  {
    Interlocked.Increment(ref _createdCount);
    throw new InvalidOperationException("ctor boom");
  }

  internal static int CreatedCount => Volatile.Read(ref _createdCount);
}

/// <summary>非 Lazy + 构造失败：验证 <c>TypeInitializationException</c> 与"永久 faulted"。</summary>
[Singleton(Lazy = false)]
internal sealed partial class GeneratedFaultedSingleton
{
  private GeneratedFaultedSingleton()
  {
    throw new InvalidOperationException("eager boom");
  }
}

/// <summary>非 Lazy 正常路径：holder 静态字段持有实例。</summary>
[Singleton(Lazy = false)]
internal sealed partial class GeneratedEagerSingleton
{
  private GeneratedEagerSingleton()
  {
  }
}

/// <summary>静态初始化顺序夹具：用户静态字段在声明处直接引用 Instance。</summary>
[Singleton]
internal sealed partial class GeneratedStaticOrderSingleton
{
  internal static readonly GeneratedStaticOrderSingleton Default = GeneratedStaticOrderSingleton.Instance;

  private GeneratedStaticOrderSingleton()
  {
  }
}

/// <summary>非 sealed：生成的锁成员为 protected，派生类可访问。</summary>
[Singleton]
internal partial class GeneratedProtectedSingleton
{
  protected GeneratedProtectedSingleton()
  {
  }
}

/// <summary>派生探针：证明非 sealed 单例的 protected 锁在派生类中可用。</summary>
internal sealed class GeneratedProtectedSingletonProbe : GeneratedProtectedSingleton
{
  internal bool CanAccessProtectedLocks() => Locker is not null && AsyncLocker is not null;
}

/// <summary><c>GenerateLocks = false</c>：不生成 Locker / AsyncLocker。</summary>
[Singleton(GenerateLocks = false)]
internal sealed partial class GeneratedNoLockSingleton
{
  private GeneratedNoLockSingleton()
  {
  }
}
