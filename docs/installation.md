# 安装与环境

## 装包

```bash
dotnet add package SbBitConverter
```

不需要再装 `Sb.Extensions`。它已经编进包内，跟着主包一起引用。

## 目标框架

| TFM | 说明 |
|---|---|
| `netstandard2.0` | 最宽，带齐 BCL 补齐包 |
| `netstandard2.1` | 同上，UDS 不可用 |
| `net6.0` | |
| `net8.0` | |
| `net10.0` | |
| `net11.0` | |

按项目的目标框架自动选最近的 `lib/{tfm}`，没有额外开关。

## 包里长什么样

```
lib/{tfm}/SbBitConverter.dll        特性定义
lib/{tfm}/Sb.Extensions.dll         全部运行时能力
lib/{tfm}/*.xml                     XML 文档
analyzers/dotnet/roslyn5.12/cs/     生成器：Roslyn ≥ 5.12
analyzers/dotnet/roslyn4.8/cs/      生成器：Roslyn 4.8 – 5.12
analyzers/dotnet/roslyn4.3/cs/      生成器：Roslyn 4.3 – 4.8
build/SbBitConverter.targets        按宿主 Roslyn 版本挑选上面三层
docs/                               本目录的 markdown
```

`SbBitConverter` 包只带特性，不带运行时类型。`BigAndSmallEndianEncodingMode`、`BitSpan` 这些都在 `Sb.Extensions.dll` 里，命名空间是 `Sb.Extensions.*`。

## Roslyn 版本与降级

生成器按宿主编译器的 Roslyn 版本挑一份，只用一份，避免同一份代码被两个版本同时加载。

| 宿主 Roslyn | 用哪一层 |
|---|---|
| ≥ 5.12 | `roslyn5.12` |
| 4.8 – 5.12 | `roslyn4.8` |
| 4.3 – 4.8 | `roslyn4.3` |
| < 4.3 | 全部移除 |

低于 4.3 时构建会给一条警告：

```
warning SBBITCONVERTER0001: SbBitConverter 源生成器已被禁用，因为需要 Roslyn 4.3 及以上版本。
```

特性仍然能编译通过，因为特性本身在主程序集里。但 `ToByteArray` 这些成员不会生成，调用处是 CS1061。

## 语言版本

生成的代码按 C# 7.3 语法写，不依赖 `preview`。消费方项目保持默认的 `LangVersion` 即可。

## 运行时依赖

| 目标 | 依赖 |
|---|---|
| 全部 | `CommunityToolkit.HighPerformance` |
| `netstandard2.1` | `System.Runtime.CompilerServices.Unsafe` |
| `netstandard2.0` | `System.Buffers`、`System.Memory`、`System.Runtime.CompilerServices.Unsafe`、`System.Threading.Tasks.Extensions`、`Microsoft.Bcl.AsyncInterfaces`、`Microsoft.Bcl.Memory` |

现代 TFM 上的版本由包解析决定，正常 restore 即可。

## 升级

0.8.x 升到 0.9.0 有破坏性变更，步骤见 [0.8-to-0.9.md](migration/0.8-to-0.9.md)。
