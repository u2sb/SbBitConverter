# 排障

按报错或现象查，每条给一个能验证的动作。

## 编译报 CS0636 / CS0625

`[FieldOffset]` 没有配 `[StructLayout(LayoutKind.Explicit)]`。

```csharp
[StructLayout(LayoutKind.Explicit)]   // 补这个
[SbBitConverterStruct]
public partial struct Frame { ... }
```

结构体容器不补 `[StructLayout]`，必须自己写。数组容器会补，但你自己写了就按你的来。

## 编译全绿，成员却不存在

调用处 CS1061，但生成器没报错。三个可能：

1. 类型是泛型、嵌套、`file` 局部 —— 生成器在命名空间层级造了个同名幽灵类型，SBBIT0010。
2. 类型漏了 `partial` —— 这时通常有 CS0260；只报 CS1061 时检查是不是另一个同名类型。
3. 一个 `[FieldOffset]` 都没有 —— SBBIT0003，什么都不生成。

打开 `<EmitCompilerGeneratedFiles>true</EmitCompilerGeneratedFiles>` 看 `obj/.../generated/` 下有没有对应的 `.g.cs`，比猜快。

## 某个字段读出来总是 0

SBBIT0002。该字段被跳过，一个字节都没写。常见原因：`readonly`、没有 setter、引用类型、`decimal`。

改成可写的定长 unmanaged 字段，再编译。

## 帧长比协议表多一截

SBBIT0001。协议表里的 `char`（1 字节）在 C# 里是 2 字节。把所有 `char` 换成 `byte`，`bool` 换成 `byte` 或按协议约定处理。

## AsSpan 长度不对，或越界写崩溃

数组容器的 `Length × ElementSize` 与实际元素尺寸对不上。看 SBBIT0006 / SBBIT0007：

- 自定义元素没写 `ElementSize`
- 写了 `ElementSize`，但和 `sizeof(元素)` 不一致

`ElementSize` 必须等于元素实际字节数。

## 传了 true，编码模式不对

```csharp
frame.ToByteArray(true);   // 落到旧重载，等价于 ABCD
```

容器生成的 `ToByteArray(mode)` 不接受 `bool`。传 `true` 会走泛型扩展的旧重载，模式被静默改成 `ABCD`。

改成显式枚举：

```csharp
frame.ToByteArray(BigAndSmallEndianEncodingMode.ABCD);
```

## net8 及以下，单例的 Locker 编译不过

0.9.0 之前生成的锁别名指向一个不存在的类型，报 CS0246。0.9.0 改为 `object`，升级包即可。

升级后 `lock (Locker)` 在 net9+ 和旧 TFM 上都能编译，行为不变。

## Lazy = false 后一直抛 TypeInitializationException

静态构造只执行一次。构造器第一次抛异常，该类型就永久 faulted。日志里找第一次构造时的异常，修掉，再重启进程。

不确定构造会不会失败，用默认的 `Lazy = true`，异常可以被捕获，下次访问还会再试（缓存的是同一个异常实例）。

## InvalidArrayLengthException

缓冲比 `Unsafe.SizeOf<T>()` 短。异常消息带 `Expected` 和 `Actual`。

协议层常见原因：把“寄存器个数”当成了“字节数”。一个寄存器 2 字节。

## 奇数长度抛 ArgumentException

`BADC` / `CDAB` 按 2 字节单元解释，长度必须是偶数。`DCBA` / `ABCD` 没有这个限制。

## decimal 解码后是乱码

只支持默认模式 `DCBA`。其他模式会把 `decimal` 的内部位模式打乱，解不回来。跨端传输先转定点整数。

## View 用完就崩

`View` 是 `ref struct`，指向的缓冲失效后不能再用。检查三件事：

- 是否跨了 `await`
- 缓冲是否被池回收
- 是否在 `View` 生命周期外改了容器

需要跨 `await`，用容器本身，或者先 `ToPooledBytes()` 把数据拷出来。

## readonly struct 没有 ReadFromBytes

生成器对 `readonly struct` 只发射只读路径。要就地解码，改成可写容器。
