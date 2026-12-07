# 扩展 API

默认只生成四个核心成员。需要“不抛异常”“池化”“零拷贝视图”时，在特性上加 `GenerateExtendedApi = true`：

```csharp
[SbBitConverterStruct(GenerateExtendedApi = true)]
[StructLayout(LayoutKind.Explicit)]
public partial struct Header { ... }

[SbBitConverterArray(typeof(int), 4, GenerateExtendedApi = true)]
public partial struct Int4 { }
```

打开后追加 `TryRead`、`TryWriteTo`、`ToPooledBytes`、`View`、`ReadOnlyView`。核心成员的签名和行为不变。

## TryRead / TryWriteTo

```csharp
if (!Header.TryRead(data, out var header))
{
    // 缓冲不足，header 是 default
}
```

`TryRead` 是静态方法，长度不够返回 `false`，不抛异常。`TryWriteTo` 是实例方法，目标缓冲不够同样返回 `false`。

两个方法只判断长度，不校验内容。协议层的校验（CRC、功能码）仍然要自己做。

## ToPooledBytes

```csharp
using var pooled = frame.ToPooledBytes();
ReadOnlySpan<byte> bytes = pooled;   // 隐式转换
int length = pooled.Length;
```

`PooledBytes` 从池里租数组，`Dispose` 时归还。几个容易踩的点：

- `Length` 是有效负载长度。池返回的数组通常更长，不要用底层数组的长度。
- 重复或并发 `Dispose` 只归还一次，安全。
- 默认不清零。敏感数据先设 `ClearOnDispose = true`，代价是一次 O(n) 清零。
- 释放后再访问 `Span` 抛 `ObjectDisposedException`。

## View / ReadOnlyView

`View` 是嵌套的 `ref struct`，直接在字节缓冲上按模式读写，不拷贝。它不是方法，创建要用 `TryCreate`：

```csharp
if (SensorFrame.View.TryCreate(buffer, out var view))
{
    view.Temperature = 26;               // 写入 buffer 偏移 0..2
    short t = view.Temperature;
}
```

`TryCreate` 有两个重载：

```csharp
static bool TryCreate(Span<byte> buffer, out View view);                                  // 用特性默认模式
static bool TryCreate(Span<byte> buffer, BigAndSmallEndianEncodingMode mode, out View view);
```

结构体容器的 `View` 成员名就是字段名，属性 getter/setter 各走一次编解码。`ReadOnlyView` 只有 getter。

数组容器的 `View` 按元素访问，没有字段名：

```csharp
if (Int4.View.TryCreate(buffer, out var view))
{
    view.Set(0, 1234);
    int first = view.Get(0);

    Span<int> native = view.AsNativeSpan();   // 仅默认模式 + 小端机器可用
    view.CopyTo(destination);                 // 按模式解码到目标
    view.CopyFrom(source);                    // 把本机布局源编码进 view 缓冲
}
```

`Get` / `Set` 带可选 `mode`，默认用特性模式。下标越界抛 `ArgumentOutOfRangeException`。

`AsNativeSpan()` 是零拷贝重解释，只有在“缓冲内容就是本机布局”时才正确：默认编码模式、小端机器、`BitConverter.IsLittleEndian == true`。其他情况用 `Get` / `Set`。

两个视图都带 `RawBytes`，拿到整块负载的 `Span<byte>` / `ReadOnlySpan<byte>`。

## 生命周期

`View` 和 `ReadOnlyView` 都是 `ref struct`：

- 不能存进字段、不能装箱
- 不能跨 `await`
- 不能在 `Task` / `IAsyncEnumerable` 里传递
- 底层缓冲失效后不能继续用

需要跨异步边界，用容器本身或 `ToPooledBytes()`，别带视图。

## 成员冲突

打开扩展 API 后，这些名字归生成器所有，自己不能再定义：`TryRead`、`TryWriteTo`、`ToPooledBytes`、`View`、`ReadOnlyView`。重名报 SBBIT0014。
