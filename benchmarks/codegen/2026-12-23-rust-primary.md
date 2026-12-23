# Sharpest / Rust 热点与布局对齐记录

日期：2026-12-23。Rust 是运行性能、内存占用和代码生成质量的主要参照；.NET JIT/NativeAOT 只作补充。本文分析实际计时的发布 DLL，不以指令数或布局相同代替完整性能与内存验收。

## 实测产物与配置

原始样本与统计：`benchmarks/results/2026-12-23-storage-lifetime-win-x64/`。同次构建产物：`artifacts/steady-state/2026-12-23-storage-lifetime-win-x64/`。

| 证据 | 相对产物目录的路径 |
| --- | --- |
| Sharpest 实测 DLL 反汇编、导出与导入 | `codegen/sharpest.disasm.txt`、`codegen/sharpest.pe.txt` |
| Rust 实测 DLL 反汇编、导出与导入 | `codegen/rust.disasm.txt`、`codegen/rust.pe.txt` |
| 实际二进制与 dumper 指纹 | `codegen/manifest.json`、结果目录 `summary.json` |
| Sharpest 优化前 IR、优化后代码生成前 IR | `sharpest.ll`、`sharpest.codegen.ll` |
| 同次 rustc 调用产生的优化后 IR、汇编和 DLL | `rust.ll`、`rust.s`、`rust.dll` |
| 双方实际类型布局 | `codegen/sharpest.layout.txt`、`codegen/rust.layout.txt` |

目标均为 `x86_64-pc-windows-msvc`、CPU `x86-64`，算法、迭代数、输入种子和外部 C ABI 对应；先验证输出，再计时。Sharpest 为 LLVM 20.1.2、`default<O2>` IR 管线、目标机器代码生成级别 Default（2）；Rust 为 rustc 1.98.1/LLVM 22.1.8、`opt-level=2`、`panic=abort`。双方目标与名义 O2 已对齐，LLVM 版本、前端和后端成本模型仍有差异，不能称为优化过程完全相同。没有为了匹配反汇编而更改基准算法或整数语义。当前两个内核的输入和掩码保证被执行的整数加减乘不溢出；带符号种子也经过 oracle 检查。

旧批次 `2026-12-23-rust-primary-win-x64` 的 Sharpest 机器代码生成级别为 Aggressive（3），其原始样本与统计保留作探索证据。本批修正为 Default（2）后重新构建和计时；不是对旧结果改标签。对比两批实际 DLL，两个 Sharpest 热循环的指令文本保持一致，整数函数尾部有分支与共享退出序列差异。批间耗时波动不能据此解释为优化级别变化的因果收益。

当前批次在源码作用域接入 StorageDead 和 LLVM lifetime 标记后重跑。结果目录的 `codegen-baseline-comparison.json` 确认 Sharpest DLL 的整个 .text 节与先前 O2 基线字节相同，以下热点位置与指令观察仍成立；本次计时波动不作为生命周期标记的性能收益。布尔表示的两个探索候选均已回退，记录见 `2026-12-23-bool-representation-experiments.md`。

Windows/i9-9900/高性能电源模式；温度、频率和后台负载未锁定。四实现共用预热后的 .NET 宿主，Rust 与 Sharpest 均经相同形式的 C ABI 委托调用。DLL 加载、CRT 初始化和统计处于计时窗口外，边界调用计入计时。

## 性能主报告

7 个独立进程，每进程每实现每案例 15 个样本，合计 840 个计时输出均通过独立 oracle。

| 案例 | Sharpest 中位数 ms | Rust 中位数 ms | Sharpest/Rust 中位比 | 进程成对均值比 | 校正单侧上界 |
| --- | --- | --- | --- | --- | --- |
| integer | 16.8885 | 20.7277 | 0.8148 | 0.8109 | 0.8142 |
| structs | 11.2893 | 10.5766 | 1.0674 | 1.0708 | 1.0807 |

以案例成对均值比计算的几何均值为 **0.9318**，按整个进程跨案例联合重采样的校正上界为 **0.9369**。当前两项的几何均值探索门槛在 1.10 以内；结构体仍有约 6.7% 的中位耗时差距，其单项校正上界为 1.0807。中位比与成对均值比是不同统计量，不混用。原始报告的 `FullPerformanceAcceptance=false`；未测实际分配/回收、文本、真实模块和业务内存。

## integer：Sharpest 当前更快，Rust 仍是参照

实际导出 RVA：Sharpest `integer=0x1000`，Rust `integer=0x1000`。Sharpest 热循环为 RVA `0x1030..0x109D`，Rust 为 `0x1020..0x10D5`，均含末尾回跳指令。

| 静态观察 | Sharpest | Rust |
| --- | --- | --- |
| 热循环指令条数 | 36 | 51 |
| 热循环 imul 条数 | 5 | 7 |
| 优化后 IR 的余数 | 三个 urem | 两个 urem、最后一个 srem |
| 热循环中的调用/数据读写 | 无调用、无数据内存操作 | 无调用、无数据内存操作 |

Sharpest 的程序点区间证明使最后一个 `% 65521` 也能用 urem；Rust 此次优化后 IR 保留 srem，机器码中仍有 `cdqe`、算术右移和符号修正。Rust 的后端代码在循环内还出现额外的乘法/余数展开；Sharpest 的部分末轮计算出现在循环后的尾部。两者布局与循环结构不同，因此函数总大小或静态 imul 数不能直接解释所有时差。

本例说明“对齐 Rust”应当解释等价任务的成本和差距；当 Sharpest 已有经过正确性验证的更优代码时，保留该结果。不能为了让机器码看起来一致而移除有依据的优化，也不能从单一内核推论整个编译器优于 rustc。

## structs：与 Rust 的剩余差距

实际导出 RVA：Sharpest `structs=0x1120`，Rust `structs=0x10F0`。Sharpest 热循环为 RVA `0x1150..0x11D0`，Rust 为 `0x1120..0x11A4`。

| 静态观察 | Sharpest | Rust |
| --- | --- | --- |
| 热循环指令条数 | 42 | 38 |
| 热循环 imul 条数 | 1 | 1 |
| 聚合复制、Advance 调用、分配/释放 | 全部消除或不存在 | 全部消除或不存在 |
| 热循环中的数据内存操作 | 无 | 无 |
| 函数入口保存的非易失通用寄存器 | 5 个，共 40 字节 | 7 个，共 56 字节 |

Rust 使用 `lea eax,[rax+r14+3]`、`lea r11d,[r14+r11+0Bh]` 合并位置更新。Sharpest 对应路径更多使用连续 add。Rust 将布尔 xor 安排到条件选择附近，复用其设置的标志执行 cmove；Sharpest 在两次 cmove 前分别有 `test r10b,1`、`test r11b,1`。这是可以直接从实际机器码确认的差异。

目前只能判断它们是后续优化候选。要把约 6.7% 的耗时差归因于其中某项，仍需受控实验；LLVM 版本、指令选择、调度和寄存器分配都可能影响结果。布尔表示的初步单因素探索未带来采用收益，不能把它视为已经确定的瓶颈。Rust 入口保存寄存器更多却运行更快，也说明不能只按栈保存字节判断性能。双方热循环均已寄存器化，继续围绕“消除结构体复制”优化没有本例证据支持。

## 布局与内存边界

布局探针直接引用受测源码，单独构建和执行，不进入计时 DLL。Rust 使用该源码原本的默认 Rust 布局，没有擅自补 `repr(C)`。

| 类型/字段 | Sharpest | Rust |
| --- | --- | --- |
| Point 大小/对齐 | 8 / 4 | 8 / 4 |
| Point.X/Y 偏移 | 0 / 4 | 0 / 4 |
| Particle 大小/对齐 | 24 / 4 | 24 / 4 |
| Position/Velocity/Weight/Active 偏移 | 0 / 8 / 16 / 20 | 0 / 8 / 16 / 20 |

本例没有结构体布局膨胀。该结论仅适用于这个工具链和这两个类型；不建立一般 Rust 布局契约或跨语言 struct ABI。优化后两边已经将参与循环的结构体拆成标量，也没有真的在每轮放入两个 24 字节堆对象。当前没有实际堆分配，不能据此声称达到 Rust 级存活堆或独立进程内存。DLL 文件大小也不代表完整部署闭包或运行内存。

## 后续验证顺序

1. 保留结构体差距，围绕布尔条件、地址运算和调度做小范围实验；继续使用现有源码和默认发布配置报告结果，实验配置单列。
2. 比较不同 LLVM 阶段时标明版本和管线。需要同 LLVM 控制实验时另存数据，不把更换后端的影响全部归因于 Sharpest 前端。
3. 接入唯一 class 的源码移动与原生分配/drop，随后与 Rust 等价所有权负载比较完整构造、访问、转移和释放；记录分配次数/字节、峰值存活堆、allocator 保留及独立进程内存。
4. .NET JIT/NativeAOT 继续保存原始数据和补充门槛，主报告与优化优先级始终由 Rust 参照驱动。
