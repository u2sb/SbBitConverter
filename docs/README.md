# SbBitConverter 文档

## 上手

- [安装](installation.md)：目标框架、包内容、Roslyn 分层
- [快速上手](quickstart.md)：从空项目到一个能跑的读写
- [排障](troubleshooting.md)：编译报错、字段读到 0、帧长错位

## 专题

- [编码模式](guide/encoding-modes.md)：DCBA / ABCD / BADC / CDAB 的字节表
- [结构体容器](guide/struct-container.md)：逐字段布局与生成成员
- [数组容器](guide/array-container.md)：单锚点、ElementSize、内存重叠
- [扩展 API](guide/extended-api.md)：TryRead / ToPooledBytes / View
- [单例](guide/singleton.md)：`[Singleton]` 与锁成员
- [缓冲与线程](guide/buffers-threading.md)：位视图、环形缓冲、AsyncLock

## 参考

- [API](reference/api.md)：命名空间、签名、默认值、TFM 条件
- [诊断](reference/diagnostics.md)：SBBIT / SBSNG 逐条说明
- [生成产物](reference/generated-code.md)：生成器写了哪些成员

## 性能

- [性能](performance.md)：实测数字、复现方法、适用边界

## 迁移

- [0.8.x → 0.9.0](migration/0.8-to-0.9.md)
