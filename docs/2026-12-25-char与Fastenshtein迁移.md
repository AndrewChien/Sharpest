# char、UTF-16 边界与真实 Fastenshtein 静态模块迁移

日期：2026-12-25

本轮按根设计的 E06/E08 推进显式 UTF-16 边界与真实 C# 模块迁移。原生主对照始终是 Rust；C# 执行原始上游源码，用于验证迁移语义。本轮没有运行速度、GC 竞争、进程内存或构建耗时结论。

## 交付与范围

编译器新增 2 B 的 Copy char，包含全部 65,536 种 UTF-16 码元位模式；未配对代理项有效，不能挪作 niche。数值提升使用零扩展，显式窄化、增减、复合赋值、数组/List/视图、in/ref/out、模式与 Option/Result 已接通。Option<char> 当前占 4 B，与本机 Rust Option<u16> 布局探针一致；混合 struct 的 0/4/8 字段偏移另对照显式 repr(C) Rust struct，不将其推广为 Rust 默认字段顺序保证。

只读 C 导出增加 ReadOnlySpan<char>，展开为 const uint16_t* 与有符号 32 位码元长度。非空地址即使长度为零也要求 2 B 对齐；所有输入及 out int 形状统一检查后才进入函数或读取任何输入，非法形状以 70 退出。输入仍由调用者管理，同步调用期间保证可读、固定及无并发修改；多个只读输入可重叠。UTF-8 string 的编码和整数索引迁移诊断保持原契约，拥有型 Utf16String 与通用转码仍待实现。完整语义见 [RFC 0043](rfcs/0043-char-utf16-exports.md)。

真实模块来自 [Fastenshtein 固定上游](../third_party/fastenshtein/upstream.json)，提交为 4083e7423c058e28ab1a517729524761807e1e44。原始 StaticLevenshtein.cs 共 74 行；移植后的 [StaticLevenshtein.sp](../modules/Fastenshtein/StaticLevenshtein.sp)为 76 行。按逐行 SequenceMatcher 计，删除 2 行、增加 4 行，不含后缀改名：补充 using System，将 partial class 改为 static class，将两个 string 参数改为 ReadOnlySpan<char>。检查器验证完整文件只发生这些声明改动，算法体逐字保持，包括 costs[i]=++i 的求值顺序。

上游 MIT 许可证、README、原始静态和实例源码及 SHA-256 均保留。实例式/可复用工作缓冲区 API 尚未迁移，视图接口也不保留原始 null string 的行为；不能把静态方法迁移写成整个 NuGet 包或 E08 两个真实项目的完整验收。来源和接口见[模块说明](../modules/Fastenshtein/README.md)，实际读取文件、固定 char[] 并调用 DLL 的宿主见[示例](../examples/fastenshtein/README.md)。

## 正确性与边界证据

原始 C#、Sharpest dev/release、Rust opt-level 0/2 五种配置各保存 262,864 条完整记录：

- 14 种空、ASCII、中文、补充平面、组合字符、NUL 和代理项字符串两两组合，共 196 条。
- 全部 65,536 种单码元分别与 0、A、D800、FFFF 比较，共 262,144 条。
- 固定 LCG 序列的 512 对变长输入。
- 127、256、513 码元的差异、交换次序和空输入边界，共 12 条。

每条记录逐项保存两份原始 16 位码元、两个长度及距离，共 1,314,320 个标量结果。独立 Python 检查器重新生成语料，使用保留完整二维矩阵的动态规划复算；不复用上游一行缓冲区算法，也不以总和或摘要代替逐项结果。所有配置的展开记录各为 4,282,374 B，SHA-256 为 B6D17CCB18AFD7F8660D13CBF996461E2ACE33A2BB697190B84CFF994D187053。

四种 native 配置另覆盖 256 组保护页、80 组同址/重叠输入、32 次非法描述符子进程和 16 次真实 .NET 文件宿主调用。保护页两端验证零长度与最长 2,048 码元的输入，在只读页上执行并确认内容不变；非法最终描述符配合先前的不可访问输入，验证必须先检查全部形状。码元对照使用 Rust u16，保留未配对代理项语义。

175 项新专项包括 33 个共享 char 程序的 C#/HIR/native O0/O2 四条执行路径、转换/借用负例、布局、C ABI 和实际迁移模块。资源专项沿用数组/List 的正常与强制搬迁观察，char 的五组手写分配轨迹验证真实 2 B 步长。HIR 另对真实算法边界核对输入与临时 int[] 的分配/释放及请求字节；这些请求量不代表 allocator 元数据或整个进程内存。

## Rust 生成代码对齐

保存两方实际 DLL 的反汇编、PE 元数据与各自 IR/汇编，目标统一为 x86_64-pc-windows-msvc、通用 x86-64、O0/O2，未启用 LTO/PGO。Sharpest 使用 LLVM 20.1.2，Rust 1.98.1 使用 LLVM 22.1.8；两者后端版本并不相同。

release distance 导出的 Windows unwind 范围为 Sharpest 586 B、Rust 572 B。两方读取 16 位码元并进行零扩展/16 位比较，初始工作行均有向量化；Sharpest 内层循环有二项展开，Rust 仍有工作数组边界失败路径。两者各有独立的 allocator、失败与启动辅助代码，不能把整个 .text 或单一 unwind 范围直接当成性能、峰值内存或部署闭包验收。

以本轮编译器重编父轮冻结的单次/旧记录接口，两导出的 RVA 与 1,489 B .text 完全相同，SHA-256 为 810CC882C90CE8187AA5C9536912600D5624DD30D1887561B53E8DC4E67859C3。这是现有字节/复制输出代码生成的定点回归证据。

## 门禁、失败与限制

最终新跑的完整 Release 门禁通过：构建零警告/错误，6,859 项测试零失败/跳过，29 个原生示例成功，600 项源码/配置/资源/程序集前后指纹一致。175 项专项与完整回归逐名称、逐出现次数一致；父轮 6,684 项全部保留，新增 175 项。FreshFullCompilerRegression=true，不复用旧完整门禁代替本轮回归。

普通 Python 与 -O 各通过独立复核并拒绝 12 类证据损坏，包括错误标量、截断记录、保护页/别名/文件结果、来源、DLL 与门禁指纹。675 项源码快照和 60 项编译器/宿主/原生映像指纹核对通过。最终 verification/result.json 保存完整计数与机器码元数据；preparation 保存早期失败，supplement 保存字节体一致性、Rust 布局与导出范围探针及文档检查。最终档案用 archive.json 逐文件 SHA-256 封存。

准备阶段失败全部保留：

- 旧编译器首先拒绝原始 partial；只改声明后仍拒绝 char，证明迁移缺口。
- 首批 char 测试 149 项中 145 项通过，四个执行路径均揭示同一个手算预期错误：140845 应为 140844，实际 C#、HIR、native 结果一致。
- 新宿主首次构建因 switch 表达式接收者缺少括号产生 CS0019，改为 (kind%4) switch 后通过。
- 首次完整门禁在 689 项通过后发生栈溢出；单独运行原有 StackProbeTests 可复现。将新增数值转换处理从递归的大绑定方法移至 BindCast 后，14 项原有栈测试与 175 项新专项合计 189 项通过，再单独运行 175 项最终专项并重新冻结完整门禁。没有通过降低测试深度、删用例或扩大测试栈来规避回归。

新 .NET 宿主显式要求本机运行时 10.0.10，编译器 SDK 继续为 10.0.302。Rust 构建时 MSVC 输出“正在创建库”的 linker stdout warning 原文保留，不将其写成构建错误或无警告。

## 复核与后续

最终冻结目录为 benchmarks/results/2026-12-25-char-utf16-fastenshtein-win-x64/。从仓库根目录执行：

```powershell
py -X utf8 benchmarks/results/2026-12-25-char-utf16-fastenshtein-win-x64/sources/eng/verify-fastenshtein.py benchmarks/results/2026-12-25-char-utf16-fastenshtein-win-x64 --damage-checks
py -X utf8 -O benchmarks/results/2026-12-25-char-utf16-fastenshtein-win-x64/sources/eng/verify-fastenshtein.py benchmarks/results/2026-12-25-char-utf16-fastenshtein-win-x64 --damage-checks
```

完整重新生成入口见[验证说明](../benchmarks/fastenshtein/README.md)。保留父轮 copyout-records 档案，供旧 ABI 与测试实例集合对照。

下一步在此冻结模块上测量 Rust 主对照的运行、实际存活堆/进程内存、构建成本与迁移边界，原始 C# JIT/NativeAOT 仅作补充；计量每次工作缓冲区分配、CLR 固定/解码边界和空输入成本，随后推进复用 API 与第二个真实模块。完整性能、内存、GC 竞争与语言目标均保持未验收。
