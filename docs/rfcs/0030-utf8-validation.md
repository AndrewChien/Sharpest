# RFC 0030：严格 UTF-8 验证和标量解码

状态：实验，尚未冻结为 1.0 规范

日期：2026-12-24

关联：根设计第 8 节、E06；RFC 0029

## 契约

`lib/Sharpest.Text/Utf8.sp` 是普通 Sharpest 源码，直接与应用一起交给现有多文件编译链。当前尚无包管理器或自动标准库导入；调用示例见 `examples/utf8/Program.sp`。库本身不分配、不取得输入所有权，参数是临时只读借用。C# 参考宿主可以把同一源文件作为 C# 编译输入。

- `Utf8.TryDecodeNext(ReadOnlySpan<byte> data, ref int byteOffset, out int scalar)`：从指定字节位置严格解码一个 Unicode 标量；成功后 offset 加上编码宽度。负位置、到达末尾、过大位置、非法或截断编码均返回 false，保持 offset 不变，scalar 为零。位置可以从任何字节开始，不要求此前内容有效。
- `Utf8.TryCountRunes(ReadOnlySpan<byte> data, out int runeCount, out int errorOffset)`：严格验证完整输入并计数。有效空输入返回 true、0、-1；其他成功同样以 -1 表示无错误。失败返回 false，runeCount 为零，errorOffset 指向首个非法或不完整序列的起始字节，不返回部分计数。此错误位置对齐 Rust Utf8Error.valid_up_to。

只接受最短的 1–4 字节表示；拒绝代理项和大于 U+10FFFF 的编码、C0/C1、F5–FF、孤立续字节与任何截断序列。NUL、BOM、组合符号及 Unicode 非字符都是合法标量，不被过滤；不执行规范化、文化比较或替换修复。标量以现有 int 返回，数值域只在成功时承诺为 0..10FFFF 且排除 D800..DFFF，尚未增加语言级 Rune 类型。

长度与 offset 都是非负 i32。先确认 offset 在输入中，再用 length-offset 检查剩余字节；此后 index+1..3 不会溢出。输入长度中的每个字节至少推进一次，标量计数不超过字节长度。整段验证先按十六字节跳过 ASCII 前缀，独立循环处理剩余 ASCII 尾段，再按 1/2/3/4 字节宽度检查序列；多字节路径先检查剩余长度，再通过固定长度的安全 Slice 检查续字节及首续字节范围，不构造标量值。只有确认完整序列有效后才推进 offset 和内部计数，失败时公开计数仍为零。TryDecodeNext 继续独立提供逐标量解码契约。

## 有效性与借用边界

只读视图只约束本次借用，不将调用者持有的可写数组永久变成有效 UTF-8。后续拥有型 string 的构造必须在取得独占所有权或完成复制之后建立并维持不可变有效性；不能把一次 TryCountRunes 的返回值当作可写缓冲区的永久证明。

本轮不改变 C# string.Length、char 索引或 foreach 的含义。根设计的 UTF-8 string、显式 Utf16String、迁移诊断和零分配静态字面量仍需后续实现，默认编码决策尚待 E06 的完整迁移实验评审。

## 验证

34 个手工边界向量同时经过独立 HIR 和实际 C# 编译执行，另检查输入缓冲区资源。原生 O0/O2 与同源 C# 的批量探针使用 BCL Rune 编解码作独立参考：全部 1,112,064 个合法 Unicode 标量、全部长度不超过 2 的 65,793 个字节串、276,480 个编码边界组合及 100,000 个固定种子输入/位置组合；核验标量、宽度、失败 offset/scalar 以及完整计数/错误位置。

Rust 主对照直接使用标准库 str::from_utf8 和 chars，不复制 Sharpest 解码算法。四字节 ABI 适配器用于正确性，Sharpest 可能分配临时数组，不能作为解码速度或零分配 ABI 的证明。完整缓冲区任务分别计数和累加标量，覆盖 ASCII、中文、混合 Unicode、尾部非法字节和任意字节；保存实际 DLL、优化 IR、反汇编和堆 API 观察。Python 使用独立的严格 UTF-8 codec 重放探针摘要与任务输出，并检查编码字节和 UTF-16 码元数。

代码大小、测试输出和请求堆字节不能替代计时、完整进程内存与应用迁移证据。此 RFC 是 E06 的前置实现，不声明 E06 或 Rust 性能/内存总验收完成。
