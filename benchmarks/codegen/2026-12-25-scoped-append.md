# 按函数限定的动态字符串追加修正

日期：2026-12-25。Rust 是性能、内存与反汇编主对照；.NET 仅运行计时宿主。对应进度第 103 项。

## 实现与范围

上一轮三个候选均因逐项回退被拒绝。本轮保留原追加 helper 的溢出、空值和增长检查位置，只在复制尾部以 `llvm.is.constant.i1` 判断“小后缀或静态相同缓冲区”是否可以在编译期确定。确定为真时保留原短复制，一般未知策略使用原通用 `llvm.memcpy`，并附加 `sharpest.dynamic.append` 元数据。该 intrinsic 是编译期提示，保守折叠会影响优化机会，不改变复制语义。

默认 O2 后遍历实际存活指令，仅选择仍带标记的函数；没有标记则不增加管线。LLVM C pass runner 只接受模块，因此对未选中的函数临时设置 optnone/noinline，并暂时移除 alwaysinline，在 finally 中逐项恢复其原属性。晚期清理只作用于选中函数，选中函数内的其他循环仍可能改变；不声称仅处理某一个追加循环。显式 `SHARPEST_LLVM_PASSES` 继续完整覆盖默认管线，O0 不运行新增优化。

```text
function(loop-mssa(simple-loop-unswitch<nontrivial>),instsimplify,correlated-propagation,sccp,simplifycfg,loop(loop-deletion),simplifycfg)
```

追加 instsimplify 与 correlated-propagation 后，支配条件 count==0 能传播到加法与溢出检查，版本化出的空循环得以删除，不必提前移动原空检查。运行管线后再次进行 LLVM 模块验证。混合模块回归直接比较实际优化后函数 IR，并验证原 alwaysinline/noinline/optnone 的恢复；无存活标记的自身追加模块要求生成相同 COFF 对象，显式默认管线用于提供未追加晚期优化的控制。

## 产物与 Rust 机器码

四个固定片段导出的整个 DLL 与 Current 逐字节相同；这是分析器强制的不变量。固定套件的 Candidate/Current 采样差异不能称作本次编译器的收益或回退。动态导出仍包含构造、UTF-8 验证、追加与散列，不能把全部代码大小或时序归因于复制。

| 套件/导出 | Candidate 字节 | Current 字节 | Rust 字节 |
|---|---:|---:|---:|
| 固定 append | 649 | 649 | 456 |
| 固定 concat_loop | 405 | 405 | 516 |
| 固定 self_append | 537 | 537 | 396 |
| 固定 dynamic_append | 683 | 683 | 481 |
| 固定套件整个 DLL | 9,728 | 9,728 | 118,272 |
| 动态 append_length | 1,899 | 1,942 | 763 |
| 动态套件整个 DLL | 8,192 | 8,704 | 116,736 |

动态 Candidate 在 VA 0x180001523 检查空后缀，并跳到结果路径；非空循环在 VA 0x180001555 调用链接的通用复制，不再逐次经过短复制宽度选择链。容量、32 位长度上限和增长时的来源修正仍存在。Rust 对照的同一实际 DLL、IR、汇编及反汇编保留，继续比较其非空追加、增长和 memcpy 调用；Rust 导出更小仍是需要解释和改进的差距。

## 计时与证据协议

固定 32 项和动态 40 项分别汇总，任务、输入、调用次数、十次预热及十五样本全部沿用。Candidate、Current、Previous、Rust 各七个独立进程，按组轮转、奇数组反序。Current 为无条件短复制生产版；Previous 为短复制前版本。三个控制均复用冻结原二进制并核对 SHA-256，没有为本轮重写 Rust 算法。正式计时期间不并行编译、回归或独立重验证。

逐项先取进程内每次调用中位数，再按序号配对对数比值；总体是各任务等权几何平均，两套不再次合并。Candidate/Rust、Candidate/Current、Candidate/Previous 的逐项与总体共 222 个声明共享 Bonferroni 校正，精确七进程 bootstrap 的 1,716 个加权计数组合等价于 823,543 个有序重采样。上下界分别按单侧家族 95% 解释；跨一不表示等效。所有下界大于一的结果与托管 GC 记录均保留。

本轮没有新的独立进程内存或编译耗时结论。堆观察核对分配、增长、释放和请求峰值，不包含 allocator 元数据、realloc 内部瞬态或整个进程占用。固定 DLL 相同也不意味着动态 EXE 或其他程序的文件、运行内存完全相同。

## 正式结果与取舍

接纳为当前生产版的局部改进：固定片段整个 DLL 不变，动态长度相对 Current 的总体与 26 个单项确认改善，另外 14 项未能判定，未检出明确回退。这个结论不表示所有输入零回退，也不表示语言整体达到 Rust。相对短复制前 Previous 仍有五项明确较慢，必须继续保留为未解决的历史代价。

总体动态 Candidate/Rust 为 0.839244，但主要收益来自两个零长度任务。仅为解释结果，38 项非空任务的描述性几何均值分别为 Candidate/Rust 0.997591、Candidate/Current 0.973727、Candidate/Previous 1.004846；这些不是新增独立验收或显著性声明，不改变原有 222 项家族。零长度 count=257/4096 相对 Current 的比值为 0.075248/0.010182。

此前一字节/4,096 次追加相对短复制前版本约慢 14.81%；本批 Candidate/Current 为 0.875961，上界 0.881399，Candidate/Previous 为 1.003722，区间跨一，因此可确认改善当前版本，但不能声称已证明等同或超过 Previous。对 Rust 同任务为 0.999289，区间也跨一。

| 套件 | 比较 | 几何均值 | 校正单侧下界 | 校正单侧上界 | 上界小于一 | 下界大于一 | 跨一 |
|---|---|---:|---:|---:|---:|---:|---:|
| fixed | Candidate/Rust | 0.883803984 | 0.878465236 | 0.887282861 | 26 | 0 | 6 |
| fixed | Candidate/Current | 1.003168827 | 0.992101474 | 1.010811529 | 2 | 0 | 30 |
| fixed | Candidate/Previous | 0.919179220 | 0.906204800 | 0.929662079 | 18 | 0 | 14 |
| dynamic | Candidate/Rust | 0.839244221 | 0.832621058 | 0.853869378 | 7 | 2 | 31 |
| dynamic | Candidate/Current | 0.814936265 | 0.809010342 | 0.823894208 | 26 | 0 | 14 |
| dynamic | Candidate/Previous | 0.823805445 | 0.817225036 | 0.838138227 | 2 | 5 | 33 |

固定 Candidate/Current 的两个上界小于一只反映相同 DLL 的进程采样差异，不是本轮代码优化。没有删掉这两个“有利”结果，也不把它们当收益。

全部下界大于一的单项如下：

| 套件 | 比较 | 案例（count, length） | 比值 | 下界 | 上界 |
|---|---|---|---:|---:|---:|
| dynamic | Candidate/Rust | [4096, 3] | 1.047938152 | 1.033202840 | 1.066138920 |
| dynamic | Candidate/Rust | [4096, 9] | 1.025373360 | 1.010698514 | 1.038786303 |
| dynamic | Candidate/Previous | [257, 3] | 1.038569712 | 1.025407211 | 1.056303586 |
| dynamic | Candidate/Previous | [4096, 3] | 1.048514016 | 1.030163103 | 1.069442039 |
| dynamic | Candidate/Previous | [257, 7] | 1.014119006 | 1.003174185 | 1.029625905 |
| dynamic | Candidate/Previous | [4096, 7] | 1.018886182 | 1.006051068 | 1.041400828 |
| dynamic | Candidate/Previous | [4096, 9] | 1.026419666 | 1.016034558 | 1.043234445 |

Rust 的两项明确差距为 4,096 次追加、后缀 3/9 B，分别慢约 4.79%/2.54%。这些仍是主目标差距；不能因为已经快于当前 Sharpest 就视作通过 Rust 逐项门槛。Previous 的五项剩余代价也没有被总体约 17.6% 的改善覆盖。

固定套件保存 7 条单次 Gen0 事件，无 Gen1/Gen2；动态套件没有被计时样本中的托管 GC。原记录与全部样本参与同一分析，没有剔除 GC 样本或重跑替换；这属于宿主干扰，不是原生字符串采用 GC。

## 正确性与复核

完整 Release 回归 5,619 项、26 个原生示例通过；追加与后端专项 127 项通过。固定 O0/O2 共核验 3,496 个源级输出和 46,080 份完整保护页缓冲区，动态 O0/O2 核验 1,200 个输出，另有 84 份实际堆观察。计时逐次核验固定 13,816,320、动态 1,142,400 个输出，总计 14,958,720。动态五个常量长度 EXE 与 Current 相同，不外推为一般动态程序的内存结论。

归档 `benchmarks/results/2026-12-25-scoped-append-win-x64/` 的 primary 保存完整输入、实际 O0/O2 DLL/COFF/IR、反汇编、控制产物、宿主、采样、TRX、原生示例和逐文件哈希。validation/preflights.zip 保存 470 份未计时预检查及其清单，涵盖仅门控、添加标记、初始局部清理、提前空返回和最终相关传播检查；失败或被替代的方案没有混入正式批。历史三个失败计时批继续保存在原 bounded-copy 归档。

普通与 Python -O 各 43 类破坏检查验证原始输出、重复/缺失采样、宿主与二进制指纹、预热、顺序、GC 计数、保护页和堆请求；每次还独立枚举 823,543 个有序 bootstrap 重采样核对端点。修改分析器只为复用统计协议与新的回归计数，历史 primary 仍可由现行默认分析器完整回放，旧归档保持原字节。

```powershell
py -X utf8 eng/verify-scoped-append.py benchmarks/results/2026-12-25-scoped-append-win-x64 --worktree .
py -O -X utf8 eng/verify-scoped-append.py benchmarks/results/2026-12-25-scoped-append-win-x64
py -X utf8 eng/test-bounded-copy-evidence.py benchmarks/results/2026-12-25-scoped-append-win-x64/primary --analyzer eng/analyze-scoped-append.py
```

重建与新采样使用 eng/measure-scoped-append.ps1；Prepare 需要先完成当前源码对应的 scoped-append 专项日志和 eng/verify.ps1 全回归，Measure 校验准备后的源码、工具链和控制指纹。输出目录必须新建。旧 measure-bounded-copy 入口拒绝误用本轮编译器复现历史实验，复现旧候选应使用其冻结工具。

下一步优先解释 3/9 B 动态后缀相对 Rust 的剩余差距，并补充逐次变化长度的真实文本负载与构建成本；随后继续 E06 迁移、UTF-16 边界及插值/格式化。新的晚期函数处理可能增加编译工作，尚无独立编译速度证据；更大混合模块、旧 CPU 与跨主机验证继续保留。完整性能、内存、C# 兼容及快于 GC 对照的目标仍未验收。
