; Unshipped analyzer release
; https://github.com/dotnet/roslyn-analyzers/blob/main/src/Microsoft.CodeAnalysis.Analyzers.ReleaseTrackingAnalyzers.Help.md

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
SBBIT0001 | SbBitConverter.SourceGenerator | Info | 类型为 char/bool —— C/C++ 直觉陷阱；数组元素与结构体字段两侧均已覆盖。目标级别 Warning
SBBIT0002 | SbBitConverter.SourceGenerator | Info | 字段类型尺寸不可用，该字段被跳过。目标级别 Warning
SBBIT0003 | SbBitConverter.SourceGenerator | Info | 标注了 [SbBitConverterStruct] 但无 [FieldOffset] 字段。目标级别 Warning
SBBIT0004 | SbBitConverter.SourceGenerator | Error | [SbBitConverterArray] 的 Length/ElementSize 非法
SBBIT0005 | SbBitConverter.SourceGenerator | Info | decimal 元素配非默认编码模式无意义。目标级别 Warning
SBBIT0006 | SbBitConverter.SourceGenerator | Error | 元素尺寸无法推断且未指定 ElementSize —— 布局尺寸退化为 0 造成越界读写
SBBIT0007 | SbBitConverter.SourceGenerator | Error | ElementSize 与元素实际尺寸不一致 —— 布局尺寸与 Span 长度来自不同乘积
SBBIT0008 | SbBitConverter.SourceGenerator | Error | 元素类型不是 unmanaged 值类型
SBBIT0009 | SbBitConverter.SourceGenerator | Error | Length × ElementSize 溢出 Int32，布局尺寸回绕
SBBIT0010 | SbBitConverter.SourceGenerator | Error | 目标类型形状不受支持（泛型 / 嵌套 / ref struct / 非 partial）
SBBIT0011 | SbBitConverter.SourceGenerator | Error | 同一类型同时标注两个容器特性，会生成重复成员
SBBIT0012 | SbBitConverter.SourceGenerator | Error | 自带 [StructLayout] 缺少正的 Size —— 生成器无法补发，容器退化为单元素大小
SBBIT0013 | SbBitConverter.SourceGenerator | Error | 生成器内部错误（已隔离）：单个类型跳过，其余类型照常生成
SBBIT0014 | SbBitConverter.SourceGenerator | Error | 生成成员与用户成员同名（CS0102/CS0111/CS0229），不生成
SBBIT0015 | SbBitConverter.SourceGenerator | Info | 指针宽度在运行期确定（AnyCpu）：结构体发 Unsafe.SizeOf<nint>()，数组元素需显式 ElementSize
SBBIT0016 | SbBitConverter.SourceGenerator | Warning | 未标注容器的多字段复合类型按整块字节序变换，字段值会静默互换；建议标注 [SbBitConverterStruct]
SBSNG0001 | SbBitConverter.SourceGenerator | Error | [Singleton] 目标类型不是 partial —— 生成分部无法合并（CS0260），不生成
SBSNG0002 | SbBitConverter.SourceGenerator | Error | [Singleton] 目标类型缺少无参实例构造器 —— 生成的 new T() 无法编译，不生成
SBSNG0003 | SbBitConverter.SourceGenerator | Error | [Singleton] 目标类型是泛型 —— 静态 Instance 按封闭泛型分裂，v1 不支持，不生成
SBSNG0004 | SbBitConverter.SourceGenerator | Error | [Singleton] 目标类型是嵌套类型 —— 生成产物需带外层类型链，v1 不支持，不生成
SBSNG0005 | SbBitConverter.SourceGenerator | Error | [Singleton] 目标类型不是普通 class（struct/interface/static/abstract/record），不生成
SBSNG0006 | SbBitConverter.SourceGenerator | Error | [Singleton] 目标类型是 file 局部类型 —— 生成分部无法合并，不生成
SBSNG0007 | SbBitConverter.SourceGenerator | Error | [Singleton] 类型自身或基类已有 Instance/Locker/AsyncLocker 成员 —— 成员冲突，不生成
