# 单例

`[Singleton]` 给 `partial class` 补 `Instance` 和两个锁成员。不用反射，不占继承位，也不需要在启动时注册。

## 用法

```csharp
using Sb.Extensions.Singletons;

[Singleton]
public sealed partial class ConfigService
{
    private ConfigService() { }

    public int TimeoutSeconds { get; set; } = 30;
}

var config = ConfigService.Instance;
```

目标类型要满足：

- `partial class`
- 非泛型、非嵌套、非 `static` / `abstract` / `record`
- 有可访问的无参构造器

生成器在另一个分部分里写 `new T()`，所以构造器可以是 `private`。

## 生成什么

```csharp
public static ConfigService Instance { get; }

private ConfigServiceLocker() ...        // sealed 类型
protected object Locker { get; }          // 非 sealed 类型
protected AsyncLock AsyncLocker { get; }
```

- `Instance`：线程安全的单例入口
- `Locker`：同步锁。目标框架 net9.0 及以上是 `System.Threading.Lock`，以下用 `object`，直接 `lock (Locker)` 即可
- `AsyncLocker`：`Sb.Extensions.System.Threading.AsyncLock`，配合 `await using`

锁字段每实例只分配一次。`sealed` 类型上两个属性是 `private`（避免 CS0628），非 `sealed` 是 `protected`，派生类能拿到。锁是给类型自己用的，外部代码访问不到；要在外部加锁，包一个公开方法。

## 参数

| 参数 | 默认 | 作用 |
|---|---|---|
| `Lazy` | `true` | 首次访问 `Instance` 时构造 |
| `GenerateLocks` | `true` | 是否生成 `Locker` / `AsyncLocker` |

`Lazy = true` 用 `LazyThreadSafetyMode.ExecutionAndPublication`。构造器抛异常时，异常实例被缓存，后续访问重抛同一个，不会反复执行构造逻辑。

`Lazy = false` 把实例放在静态字段里，第一次访问类型时构造。构造失败后该类型永久 faulted，之后每次访问都抛 `TypeInitializationException`。适合构造一定成功、且不想承担 `Lazy` 那一点开销的场景。

```csharp
[Singleton(Lazy = false, GenerateLocks = false)]
public sealed partial class FastPath
{
    private FastPath() { }
}
```

## 锁的用法

```csharp
[Singleton]
public sealed partial class Counter
{
    private Counter() { }

    private int _value;

    public void Increment()
    {
        lock (Locker)
        {
            _value++;
        }
    }

    public async ValueTask<int> ReadAsync()
    {
        await using (await AsyncLocker.LockAsync())
        {
            return _value;
        }
    }
}
```

`AsyncLock` 不可重入同一上下文之外的乱序释放，作用域用完就退。细节见[缓冲与线程](buffers-threading.md)。

## 冲突

类型自己或基类已经有 `Instance`、`Locker`、`AsyncLocker` 时，生成器报 SBSNG0007，不生成。改名字，或者关掉 `GenerateLocks`。

## 和旧写法的关系

`Sb.Extensions.Singletons.Singleton<T>` 是上一版的泛型基类，已标 `Obsolete`。它靠继承拿实例，会和业务基类打架。新代码用 `[Singleton]`；迁移时把 `class X : Singleton<X>` 改成 `partial class X`，去掉基类，其余成员不变。
