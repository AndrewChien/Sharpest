# Option / Result niche 压缩与 Rust 主对照

日期：2026-12-24。范围：RFC 0024 的物理表示、默认值、原生运输和资源清理。完整语言、性能、进程内存及构建速度验收仍未完成。

Sharpest 源码为 `benchmarks/variants/Kernels.sp`，Rust 为同目录 `main.rs`。固定 Windows x64、x86-64、Sharpest LLVM 20.1.2 O2/代码生成级别 2、Rust 1.98.1 opt-level=2/panic=abort，无 LTO/PGO。实际调用的 DLL、优化 IR、反汇编和 Rust 工具链输出均保留。Rust 始终为主对照。

## 实测大小和对齐

下表为本批两侧共同结果，大小/对齐单位为字节。Sharpest 另外把所有探针类型放进真实 O0 LLVM 模块，在优化前核对实际 LLVM ABI 大小、对齐与字段偏移；`layout-validation.dll` 和原始 IR 一并保留。Rust 使用独立 size_of/align_of 探针。

| 类型 | Sharpest | Rust |
| --- | --- | --- |
| Option<int> | 8 / 4 | 8 / 4 |
| Option<bool> | 1 / 1 | 1 / 1 |
| Option<Node> | 8 / 8 | 8 / 8 |
| Option<Point> | 12 / 4 | 12 / 4 |
| Option<Owner> | 16 / 8 | 16 / 8 |
| Result<Owner,Node> | 16 / 8 | 16 / 8 |
| Result<List<Node>,int> | 24 / 8 | 24 / 8 |
| Option<Option<bool>> | 1 / 1 | 1 / 1 |
| Option<Option<Node>> | 16 / 8 | 16 / 8 |
| Option<Flags> | 8 / 4 | 8 / 4 |
| Result<Flags,int> | 8 / 4 | 8 / 4 |
| Option<Result<Flags,int>> | 8 / 4 | 8 / 4 |
| Option<Result<Node,Node>> | 16 / 8 | 16 / 8 |
| Result<Node,Owner> | 16 / 8 | 16 / 8 |

Owner 的字段为唯一 Node 和 int；Flags 为 bool 和 int。相比父提交，Option<bool> 从 2 B 降到 1 B，Option<Owner> 和 Result<Owner,Node> 从 24 B 降到 16 B。实际资源轨迹也核对两个 Result 元素的缓冲区从 48 B 降到 32 B，List<Option<Owner>> 的初始/增长 payload 从 24/48 B 降到 16/32 B。节点分配、allocator 元数据、映像、宿主和进程工作集没有因此自动等比例缩小。

该算法只传播一个已证明的标量区间，并在另一负载可对齐放入判别位置前或后时压缩。没有使用 padding 或任意指针位；不能保证所有类型都找到 Rust 的最小布局。None 可能非零，数组必须安装正确默认值；其初始化成本仍需专门计时。

## 同任务结果与实际机器码

七个内核为 scalar、fields、niche、both、owned、boolean、embedded。boolean 覆盖 None/Some(false)/Some(true)，embedded 返回 Option<Owner>；其他五个延续上一轮任务。每项分别覆盖七种轮数与五种 int32 边界 seed，两实现共 490 输出，均经独立整数 oracle 复核；62 项源码/原生产物指纹通过核对。

| 内核 | Sharpest / Rust 函数字节数 | 已观察到的事实 |
| --- | --- | --- |
| scalar | 491 / 492 | 两侧向量化，消除临时存储和实际分配 |
| fields | 142 / 584 | Sharpest 仍为标量循环，Rust 已向量化 |
| niche | 491 / 87 | 两侧消除实际分配；Rust 保留 allocator shim 调用 |
| both | 567 / 116 | 压缩后的 Result 仍消除实际分配；循环形态不同 |
| owned | 767 / 804 | 两侧仍保留真实缓冲区/节点分配和失败前缀清理 |
| boolean | 528 / 530 | 两侧均向量化，无 alloca、load/store 或实际分配 |
| embedded | 567 / 90 | 两侧消除实际分配，Rust 仍保留 allocator shim 调用 |

实际导出函数边界来自 PE .pdata 或下一导出之前的末尾终止指令，见 `verification/hot-functions.json`。原有五个失败值热点与父提交实际指令字节完全一致；十三套其他代码生成入口的 2,392 个输出正确，十三对 Sharpest .text 均与父提交保存产物一致。故不将新的布局表示描述成这些内核的速度提升，也不把函数大小当成速度排名。

## 测试、保留失败与后续缺口

完整 `eng/verify.ps1` 最终通过：4,367 项 Release 测试，0 失败/跳过；21 个原生示例通过；宿主构建 0 警告/错误。新增 163 项检查为 32 个共用正例的 C#/HIR 与 native O0/O2、14 个布局契约、一个字节区间耗尽检查、4 项 254/255 层原生运输、12 项错误解包 panic 和 4 项布局篡改拒绝。真实/必定搬迁分配器与 O0/O2 四个组合各核对 138 条手写轨迹，包括本轮新增的十四条。

首轮完整回归为 4,365 通过/2 失败：测试在单个表达式中构造及解包全部 254/255 层，O0 的大栈帧引用未实现的 __chkstk，链接失败；O2 通过。用父提交保存的编译器运行相同源码，也出现同一个缺失符号，说明是既有后端缺口。原始源码、失败测试、受测程序集、对象和日志保留在 verification/stack-probe；并保留首轮完整日志/TRX。相同深度的编码边界回归改为构造 Some(内层 None) 与外层默认 None，仍验证最后两种编码、显式标签回退和 O0/O2 运输，35 项专项及最终完整回归全部通过。Windows 大栈帧支持仍未实现，后续优先补齐；没有用跳过测试表示已解决。

布局验证器最初误把 Sharpest 类型闭包额外列出的 Result<Node,Node> 当作探针集合不完整；已改为明确检查十四个目标类型且逐项与 Rust 比较，保留失败记录。

本批没有计时或独立进程内存测量。fields 的向量化差距、数组非零默认值的初始化成本、通用 niche 最优性、借用负载、模式匹配、错误传播、可恢复 OOM 与完整跨平台/语言目标均继续推进。

证据目录：`benchmarks/results/2026-12-24-variant-niches-win-x64/`。根目录运行 `py -X utf8 benchmarks/results/2026-12-24-variant-niches-win-x64/verify.py` 可离线复核，追加 `--worktree` 可核对本轮源码身份。后续开发无需持续匹配旧源码快照。
