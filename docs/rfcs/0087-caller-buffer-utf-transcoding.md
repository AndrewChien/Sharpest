# RFC 0087：调用者缓冲区严格 UTF 转码

状态：原型。关联 RFC 0015、0084、0086；按根设计第 8.1 节补齐显式调用者输出缓冲区。

## 接口

普通源码库 `lib/Sharpest.Text/UtfTranscoder.sp` 新增：

```csharp
bool TryDecodeUtf8Into(ReadOnlySpan<byte> source, Span<char> destination,
    out int charsWritten, out int errorOffset);
bool TryEncodeUtf8Into(ReadOnlySpan<char> source, Span<byte> destination,
    out int bytesWritten, out int errorOffset);
```

显式编译时同时提供 Utf8.sp 和 UtfTranscoder.sp。原有返回拥有数组的 TryDecodeUtf8／TryEncodeUtf8 保持接口和语义。当前普通方法不支持重载，Into 名称明确区分输出到现有存储的操作；本 RFC 不引入方法重载或 System.Text.Encoding 映射。

destination 可来自数组、List 有效前缀或安全 stackalloc。函数只借用输入和输出，不拥有、不捕获或转交缓冲区，不隐式增加数组、字符串、池或临时堆存储。

## 结果与写入约定

| 输入和容量 | 返回值 | written | errorOffset | destination |
| --- | --- | --- | --- | --- |
| 输入有效，容量足够 | true | 实际输出码元／字节数 | -1 | 写入完整有效前缀，余部保持 |
| 输入有效，容量不足 | false | 0 | -1 | 整段保持原值 |
| 输入非法 | false | 0 | 首个非法序列的原始输入偏移 | 整段保持原值 |
| 空输入 | true | 0 | -1 | 整段保持原值 |

输入验证先于容量判定：即使 destination 为空，非法输入也返回原始错误偏移；不会用容量不足掩盖后面的非法序列。UTF-16 编码长度超出 int.MaxValue 沿用 RFC 0086，返回导致溢出的输入码点起始位置，written 为零且目标保持。

UTF-8 按 Unicode scalar 严格验证；UTF-16 拒绝未配对代理项。NUL、BOM、非字符和组合序列保持，不替换、不规范化、不自动增删 BOM。偏移相对传入 source 视图；容量和 written 分别按 destination 的 char 码元或 byte 计数。

written 与 errorOffset 在所有正常返回路径上初始化。失败不输出部分结果；调用方需要分段处理、替换非法序列或恢复部分进度时，应使用另行设计的流式接口。

## 实现与所有权

第一遍完整验证并计算输出长度，不写目标；确认容量足够后第二遍转换，写入索引限定在已计算长度内。UTF-8 到 UTF-16 的长度不超过输入字节数；反向逐码点检查累计长度上限。当前使用严格标量解码，不应用未通过性能资格的 ASCII 候选。

source 为只读借用，destination 为独占再借用；所有既有视图来源、参数求值和 out 独占规则继续生效。调用结束后可再次使用或修改调用者的缓冲区。安全代码中 byte／char 存储类型不同，不能直接构造交叠的输入输出；本接口不增加原始指针、内存重解释或跨调用寿命权限。

两遍依赖同一次同步调用内输入保持有效且不变。外部不安全调用者仍负责有效区域和并发访问，不得在验证后修改内容。调用者分配缓冲区仍有其自身成本；函数内无堆请求不代表整个应用没有分配、栈空间相同、进程内存相同或速度达到目标。

## 验证与验收范围

严格 .NET 编解码独立生成完整输出及错误偏移，分别验证 C# 执行、HIR 资源模型和原生 O0／O2。覆盖精确／多余／不足／零容量、非法输入优先级、切片两端及余部哨兵、完整 Unicode scalar 域、全部单码元、代理项与 UTF-8 非法边界、只读保护页和不可访问空来源。原有数组接口测试必须完整保留。

四种实际资源配置覆盖调用者数组、栈缓冲区、重复使用、成功和两类失败。Rust 主对照使用 from_utf8、encode_utf16 和 char::decode_utf16 及调用者输出切片，实现同样的先验证、容量和失败保持约定。原生比较探针检查完整输出、两端及余部哨兵；返回数组接口作为显式分配控制。

Rust 稳定语言没有动态 stackalloc，测试桥使用有界固定栈数组，Sharpest 桥使用实际容量的动态栈缓冲区。此桥只用于行为和模块堆请求验证，不作为栈布局、进程内存或计时对齐证据。后续 [RFC 0088](0088-writable-buffer-exports.md) 开放 byte／char 可写视图的窄 C 导出，显式展开指针与长度并检查重叠；不能把内部借用布局当成稳定外部接口。

任何运行速度结论仍须另行通过 Rust 主对照及预定校准和采用门槛。本功能不替代完整语言、GC 补充、进程内存和编译速度验收；逐轮结果统一写入 docs。
