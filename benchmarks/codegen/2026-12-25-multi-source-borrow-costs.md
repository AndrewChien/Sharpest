# 多来源借用：Rust 计时与大存活集合

日期：2026-12-25。父提交：`1073fd1`。证据：`benchmarks/results/2026-12-25-multi-source-costs-win-x64/`。

本轮补齐 RFC 0037 动态选择的实际运行与存活内存证据，编译器和已有测试源码未改。Rust 是主要对照。八项计时的 Sharpest/Rust 成对耗时几何均值为 **0.978288**，九项家族校正的单侧 95% 上界为 **0.996290**，通过本套件探索门槛 1.10；四个单项的上下界仍跨 1，不能宣称逐项胜过 Rust。没有测量 GC 实现速度，也没有新的编译器提速归因或全语言验收结论。

## 负载与等价性

原有 `Kernels.sp`、`main.rs` 保持原字节：scalar 动态选择两个标量，fields 选择结构体字段，owned 选择两个拥有节点句柄，每轮更新选择的值后返回校验结果。新增 `Retained.sp` 与 `costs.rs` 的 retained：

1. count<=0 返回 seed&65535。
2. 以容量 count 创建两个 `List<Node>` / `Vec<Box<Node>>`，各构造 count 个 4 B 节点。初值为 `(seed+13*i)&65535` 和 `(seed+17*i+3)&65535`。
3. 每轮按 `(i+seed)&1` 选择两侧对应元素，更新为 `(17*value+i)&65535`；累积 `sum=(17*sum+a[i].Value+3*b[i].Value)&65535`。
4. 两块句柄缓冲区和全部节点在校验和计算期间保留，最后释放。Sharpest 以条件 ref helper 返回真实句柄位置，借助 `CollectionsMarshal.AsSpan` 保持共享源码可由 C# 直接编译。

整数回绕和掩码结果一致，Rust 使用 wrapping 算术。两侧允许正常内联、向量化和分配消除。没有通过黑箱保活或人为禁用优化制造差距。

四个导出均使用 C ABI `(int count,int seed)->int`。边界输入为 count=-1/0/1/2/31/257/4096/65536/262144 和 seed=int.MinValue/-17/0/7/int.MaxValue。两个实现的 O0/O2 共 **720 个 native 输出**通过 Python 任意精度 oracle；宿主还真正执行同一 `.sp` 的 C# 实现，另外 **720 个共享源码输出**与 native 及独立 long 算法一致。C# 在这里用于行为核对。

## 构建与实际生成代码

Windows 10.0.26300，Intel Core i9-9900（8 核/16 逻辑处理器），高性能电源方案；原始机器记录在 `process-sampling/machine.json`。Sharpest LLVM 20.1.2，Rust 1.98.1/LLVM 22.1.8；目标 x86_64-pc-windows-msvc，CPU x86-64，dev O0/release O2，无 LTO/PGO。同名 O2 不代表相同优化管线。

实际参与测量的两份 release DLL、双方反汇编、优化前后 Sharpest IR、Rust IR/汇编及 O0 产物全部归档。反汇编 manifest 的 DLL 指纹必须与计时记录一致。两个实现的 retained 更新循环都通过条件移动选择集合地址，再读取节点句柄并修改负载；Sharpest 保留一条元素长度检查，Rust 保留两条长度检查。两侧仍含容量检查和可能的增长路径，原产物观察确认本批所有边界输入均未实际 realloc。代码存在某条路径不表示该路径被本次调用执行，静态指令差异也不能直接归因计时差。

release `.text` 虚拟大小分别为 Sharpest 1,311 B、Rust 82,696 B，导出 RVA 和整个段的 SHA-256 见 `analysis.json`。Rust 段包含 CRT/helper；不把该大小当作应用部署闭包、纯内核大小或内存使用优势。

宿主与 CLI Release 构建均为零警告、零错误。Rust O0/O2 各有一条 `linker_messages` warning，内容是链接器创建库/对象的 stdout，原日志完整保存，未隐藏警告。

## 独立进程计时

预编译 .NET 10.0.10 x64 宿主关闭分层编译和动态 PGO。计时段包括 C ABI 委托调用和预分配数组的输出写入，排除进程启动、DLL 加载、十次每案例预热、oracle、编码和文件写入。每进程只加载一种 native 实现，计时不安装 heap hook；未运行 C# 参考实现。

七对独立进程交替 Sharpest/Rust 与 Rust/Sharpest 顺序；每进程十五轮，每轮按固定进程种子打乱八案例顺序。**14 个独立 PID、5,248,530 个计时输出全部核验**，无样本删除。计时段托管分配为 0 B，三代 GC 收集数为 `[0,0,0]`。该数字只描述宿主计时段，不是 GC 速度比较。

每项先取各进程十五个批次的中位数，再对七个配对进程的耗时比取几何均值。下表的毫秒列是七个进程中位数的中位数，直接相除不等于配对几何比。下、上界各自使用单侧 95% bootstrap，再对八项及总体共九项分别作 Bonferroni 校正；两列不能合称联合双侧 95% 区间。

| 案例 | count | 每批调用 | Sharpest ms | Rust ms | Sharpest/Rust 成对几何比 | 校正下界 | 校正上界 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| scalar | 257 | 8192 | 1.1845 | 1.1827 | 1.000873 | 0.990462 | 1.011903 |
| scalar | 65536 | 128 | 4.5898 | 4.5912 | 0.998687 | 0.990670 | 1.006584 |
| fields | 257 | 8192 | 1.1865 | 1.1887 | 0.985224 | 0.941615 | 1.009883 |
| fields | 65536 | 128 | 4.5841 | 4.6023 | 0.996368 | 0.993568 | 0.999139 |
| owned | 257 | 8192 | 1.8340 | 1.9153 | 0.922633 | 0.818276 | 0.972027 |
| owned | 65536 | 128 | 4.6101 | 4.6206 | 0.994386 | 0.983933 | 1.003603 |
| retained | 257 | 32 | 0.7404 | 0.7555 | 0.974447 | 0.958610 | 0.992394 |
| retained | 65536 | 1 | 6.4630 | 6.5642 | 0.956378 | 0.909616 | 0.995543 |
| 八项几何均值 | — | — | — | — | **0.978288** | **0.950399** | **0.996290** |

总体是各案例等权的耗时比，不能解释成任意混合应用端到端快 2.17%。本批 fields 长、owned 短和 retained 两规模的上界低于 1；其余四项尚未确认快于 Rust。所有较慢及宽区间样本保留。仅有七对进程，不能据此消除系统噪声、跨主机差异或尾延迟问题。

统计实现使用 1,716 个七维 composition 和多项式权重表示全部 7^7=823,543 种有序重采样；独立检查器另行直接枚举全部有序样本，并核对预设非平凡比例的上下分位数与几何均值。

## 原产物堆观察与大存活量

独立 heap 进程在优化完成的同一 DLL 模块 IAT 上安装 HeapAlloc/HeapFree/可选 HeapReAlloc 回调，累计 **360 次受观察调用**。每次的结果、分配/释放次数、峰值请求、剩余块和请求/flags 直方图均核对独立预期。scalar/fields 无实际堆分配，owned 每次两个 4 B 节点，retained 正 count 时为两个缓冲区加 2*count 个节点。

retained(262144,7) 两侧输出均为 7，分别观察到：

| 指标 | Sharpest | Rust |
| --- | ---: | ---: |
| 分配/释放次数 | 524,290 / 524,290 | 524,290 / 524,290 |
| realloc 次数 | 0 | 0 |
| 累计请求字节 | 6,291,456 | 6,291,456 |
| 峰值同时存活请求字节 | 6,291,456 | 6,291,456 |
| 峰值同时存活 HeapSize 总量 | 6,291,456 | 6,291,456 |
| 峰值块数 | 524,290 | 524,290 |
| 返回后残留块/请求字节 | 0 / 0 | 0 / 0 |

这比前序变体 retained 的 120 B 同时存活量扩大到 **6 MiB**：节点负载 2 MiB，两个句柄缓冲区合计 4 MiB。两块缓冲区各 2,097,152 B，flags 0；524,288 个节点各 4 B，Sharpest flags 8、Rust flags 0。HeapSize 与请求相等不能推导 allocator 元数据或提交页零成本。回调只覆盖该模块调用的 Windows heap API，不能代表全部内部瞬态、栈、代码页或总体内存。

## 独立进程内存

另运行 Empty/Sharpest/Rust 各七个无 hook 的独立进程，共 **21 个**，每组轮换三种顺序。每进程依次保存 BeforeLoad、AfterLoad、一次小输入预热后 AfterWarmup，以及 retained(262144,7) 返回后的 AfterWork；Empty 执行相同采样阶段但不加载 DLL。K32GetProcessMemoryInfo 保存当前工作集、进程峰值工作集、当前私有字节和峰值私有提交，21 个输出全部核对。

AfterWork 的七进程中位数，单位 B：

| 实现 | WorkingSet | PeakWorkingSet | PrivateBytes | PeakPrivateCommit |
| --- | ---: | ---: | ---: | ---: |
| Empty | 25,624,576 | 25,624,576 | 7,811,072 | 7,811,072 |
| Sharpest | 25,731,072 | 38,309,888 | 8,122,368 | 21,426,176 |
| Rust | 26,058,752 | 38,481,920 | 8,404,992 | 21,553,152 |

当前字节是在调用返回、节点释放后读取；峰值是进程创建以来的峰值，不能精确标定到校验和阶段。四阶段原始记录和全部汇总位于 `memory/` 与 `analysis.json`。这些差额混合宿主、映像、页与 allocator，未给出配对置信界；不能当作纯存活堆，不能宣布 Sharpest 总体内存胜过 Rust。堆请求相同与端到端峰值相近是两种不同观测。

## 回归关联与可复核性

本轮不改编译器或已有测试，因此复用父轮 6,128 项测试、26 个原生示例的完整门禁。`verification/compiler-parent.json` 核对父 result/tested-inputs 的指纹，并要求本批全部编译器源码、三个项目及两个根配置共 **27 项**与父回归一致。字段 `FreshFullCompilerRegression=false` 明确没有新跑完整门禁；源码/配置匹配不宣称重建程序集逐字节一致。

原始 `provenance.json` 冻结 81 项输入、宿主与 native 产物。最初独立检查在 Windows 反斜杠路径的完整覆盖上失败，初始回归证明也只匹配两个根配置；两者已修正，未改变原测量、原产物或原 manifest。最终入口对未来批次写正斜杠路径，最终检查器读取旧格式时规范化并拒绝碰撞。最终工具另存 `verification/eng/`，与测量时 `sources/eng/` 分开，来源与修正见 `verification/validation-notes.md`。

普通 Python 与 `-O` 下，30 类证据破坏均拒绝：包括等和但逐项错误的计时输出、缺失/重复样本、错误调用次数/seed/时钟、运行时策略、DLL/宿主指纹、重复 PID/时间重叠、堆计数/峰值、共享 C# 输出、内存阶段/峰值、缺失来源、伪统计和不完整父回归证明。额外的正 GC 元数据必须留在汇总中。测试在含空格的临时副本执行，最后重新核对原归档。`archive.json` 冻结最终所有文件，完整性检查与原始数据的语义检查分别执行。

```powershell
py -X utf8 eng/check-multi-source-borrow-costs.py benchmarks/results/2026-12-25-multi-source-costs-win-x64
py -O -X utf8 eng/check-multi-source-borrow-costs.py benchmarks/results/2026-12-25-multi-source-costs-win-x64
# 使用归档最终检查器离线重放：
py -X utf8 benchmarks/results/2026-12-25-multi-source-costs-win-x64/verification/eng/check-multi-source-borrow-costs.py benchmarks/results/2026-12-25-multi-source-costs-win-x64
```

重新测量使用 `eng/measure-multi-source-borrow-costs.ps1 -OutputDirectory <全新目录>`；保留父回归的相对目录，详见 `benchmarks/multi-source-borrows/README.md`。本轮没有为纯路径/验证修正重测或筛选计时。后续继续来源相关性与迁移可用性、长寿命共享负载、真实模块和跨主机验证；完整性能、内存、构建及 GC 速度验收继续保持未完成。
