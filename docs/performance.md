# 性能

这里只放实测数字，不写“高性能”这类形容词。

## 测试环境

| 项 | 值 |
|---|---|
| CPU | 12th Gen Intel Core i5-12400，6 核 12 线程 |
| 内存 | 32 GB |
| 系统 | Windows 10.0.26300 x64 |
| 运行时 | .NET 10.0.15，x64 |
| GC | Workstation，并发关闭 |
| 配置 | Release，TieredPGO 默认开启 |
| 线程 | 单线程，无 IO，无锁竞争 |

## 方法

每次操作跑 100 万或 1000 万次，预热取总量的 10%，正式测量重复 5 轮取中位数。

耗时用 `Stopwatch` 包住整个循环。分配用 `GC.GetAllocatedBytesForCurrentThread()` 在循环前后取差，再除以次数。每轮开始前 `GC.Collect()`，避免上一轮的垃圾算进来。

`ToByteArray` 这类返回新数组的操作，循环里把结果的第一个字节累加，防止调用被优化掉。

## 结果

| 操作 | 次数 | 平均耗时 | 分配 |
|---|---|---|---|
| `SensorFrame.ToByteArray()`，4 字节 | 100 万 | 3.5 ns | 32 B |
| `SensorFrame.WriteTo(span)`，4 字节 | 1000 万 | 0.9 ns | 0 |
| `new SensorFrame(bytes)`，4 字节 | 1000 万 | 1.6 ns | 0 |
| `Int4.ToByteArray()`，16 字节 | 100 万 | 35 ns | 40 B |
| `Int4.WriteTo(span)`，16 字节 | 1000 万 | 1.4 ns | 0 |
| `new Int4(bytes)`，16 字节 | 1000 万 | 7.5 ns | 0 |
| `Int4.AsSpan()` | 1000 万 | 0.5 ns | 0 |
| `int.ToByteArray(ABCD)` | 100 万 | 6 ns | 32 B |
| `span.ToT<int>(ABCD)` | 1000 万 | 2.5 ns | 0 |

分配量对得上数组头：4 字节数组占 32 B，16 字节数组占 40 B，都是 24 B 对象头加负载再按 8 字节对齐。

## 怎么读这张表

- 编码路径的瓶颈是分配，不是字节操作。`ToByteArray` 和 `WriteTo` 差近 4 倍到 25 倍，差的就是那一次 `new byte[]`。
- 解码不分配。`new SensorFrame(bytes)` 1.6 ns，`new Int4(bytes)` 7.5 ns，都是纯栈上构造。
- `AsSpan()` 只是拿一个 `Span`，0.5 ns 已经是循环本身的噪声量级。
- 结构体容器的逐字段路径比数组容器的批量路径慢一点，字段数越多差距越明显。字段少时两者都远低于一次内存分配的代价。

热路径建议：用 `WriteTo` 配复用缓冲，或者用扩展 API 的 `View` 直接在缓冲上读写。

## 波动

同一台机器重复运行，单行数字的波动在 10% 到 30% 之间，CPU 频率和后台负载都会影响。上表用于判断量级和取舍，不适合拿去做跨库对比。要做对比，用 BenchmarkDotNet，别用 Stopwatch 单跑。

## 复现

在仓库的 `Bench` 项目外新建一个控制台工程，引用 `SbBitConverter`，把下面的测量骨架粘进去：

```csharp
using System.Diagnostics;

static (double ns, long bytes) Measure(int n, Action loop)
{
    for (var i = 0; i < n / 10; i++) loop();   // 预热

    var samples = new double[5];
    long alloc = 0;
    for (var r = 0; r < 5; r++)
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        var before = GC.GetAllocatedBytesForCurrentThread();
        var sw = Stopwatch.StartNew();
        for (var i = 0; i < n; i++) loop();
        sw.Stop();
        alloc = GC.GetAllocatedBytesForCurrentThread() - before;
        samples[r] = sw.Elapsed.TotalMilliseconds * 1_000_000 / n;
    }

    Array.Sort(samples);
    return (samples[2], alloc / n);
}
```

被测模型用文档里的 `SensorFrame` 和 `Int4`，循环体分别是 `frame.ToByteArray()` 和 `frame.WriteTo(buffer)`。编译用 `-c Release`，别在 Debug 下测。

## 没测的部分

- 多线程并发下的缓存争用
- Native AOT
- ARM64
- `BitMemory`、环形缓冲、`AsyncLock` 的开销

这些要另建基准，数字不能从本页推。
