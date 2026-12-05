# SbBitConverter

[NuGet](https://www.nuget.org/packages/SbBitConverter/)

高性能字节序列化库：Span/Memory 构建 + 源生成器，不局限大小端，支持 `DCBA` / `ABCD` / `BADC` / `CDAB` 四种编码方式。

## 特点

- 高性能：Span 和 Memory 构建，生成代码走单锚点布局与批量读写路径
- 高易用：结构体打上特性即可获得 `ToByteArray` / `WriteTo` / `ReadFromBytes` 等成员，调用点可覆盖编码模式
- 编译期校验：字段宽度陷阱、布局冲突、尺寸溢出等问题在编译期给出诊断
- 可选扩展 API：`TryRead` / `TryWriteTo` / `ToPooledBytes` / 逐字段只读视图（`GenerateExtendedApi = true`）
- 附带环形缓冲、位视图、池化缓冲等配套工具（`Sb.Extensions`，随包分发）

## 快速上手

```csharp
[SbBitConverterStruct(BigAndSmallEndianEncodingMode.CDAB)]
public partial struct SensorFrame
{
  [FieldOffset(0)] public short Temperature;
  [FieldOffset(2)] public ushort Humidity;
}

var bytes = frame.ToByteArray();
var restored = new SensorFrame(bytes);
```

更多用法见 [docs/guide.md](docs/guide.md)，API 地图见 [docs/api.md](docs/api.md)，
生成器诊断逐条说明见 [docs/source-generator-diagnostics.md](docs/source-generator-diagnostics.md)。

## 目标框架

netstandard2.0 / netstandard2.1 / net6.0 / net8.0 / net10.0 / net11.0

源生成器按宿主 Roslyn 版本自动选择：最新（≥5.12）/ 4.8 / 4.3 三个分发层。

## 注意事项

本项目仍处于开发阶段，接口可能继续调整。0.8.x → 0.9.0 含破坏性变更
（位序默认值、诊断编号、`AsyncLock` 契约、命名空间扁平化等），
迁移清单见 [docs/guide.md](docs/guide.md) 的「从旧版本迁移」一节。

This project is still under development and interfaces may change.
The 0.9.0 release contains breaking changes; see the migration section in [docs/guide.md](docs/guide.md).
