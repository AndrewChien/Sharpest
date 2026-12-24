# 动态追加晚期 LLVM pass 消融与成本实验

日期：2026-12-25，对应进度第 108 项。Rust 继续作为运行性能、内存及生成代码主对照。

## 本轮范围

本轮研究默认 O2 之后的动态追加优化。候选只改动 NativeLlvm.cs 中的一条管线常量：从七步移除 sccp 和最后一次 simplifycfg，保留模块入口、存活 metadata 扫描、未选中函数的临时属性保护与恢复，以及 O0、显式管线覆盖和无标记的提前返回路径。

原序列：

    function(loop-mssa(simple-loop-unswitch<nontrivial>),instsimplify,correlated-propagation,sccp,simplifycfg,loop(loop-deletion),simplifycfg)

候选序列：

    function(loop-mssa(simple-loop-unswitch<nontrivial>),instsimplify,correlated-propagation,simplifycfg,loop(loop-deletion))

预先保存的 validation/protocol.json 要求至少一套动态组相对 Current 的总体耗时上界低于一，且所有单项和总体均无确认回退；否则恢复生产版。正式后端计时仅包含 NativeLlvm.EmitObject，不把它解释为完整构建改善或相对 Rust 编译速度的结论。

## 逐项消融

eng/ablate-append-passes.py 通过 ctypes 调用同一固定 LLVM 20.1.2，重新解析每个原始输入，按生产参数运行默认 O2、标记扫描、临时属性保护、候选晚期管线、验证、优化后 IR 保存和 COFF 发射。没有通过修改优化后 IR 伪造候选，也没有克隆模块带来的顺序差异。完整原管线必须先在所有十五个模块上复现生产 IR 和对象的每一个字节。

输入包含两套各六个后端模块，以及固定长度、动态长度和逐次变化片段三个实际运行时模块。shared 的 dynamic-1/8/32 只有一个共享标记函数；independent 的对应模块各有 1/8/32 个独立标记函数，区别与上轮保持一致。

下表的编号从零开始；“相同”指十五个模块的完整 COFF 均与生产版逐字节相同，不只是反汇编文本相似。IR 差异另行保留。

| 操作 | COFF 全部相同 | 观察 |
|---|---|---|
| 原七步 | 是 | IR 也全部相同，诊断工具自检通过 |
| 全部省略 | 否 | 七个模块对象变化 |
| 单删 0：loop unswitch | 否 | 七个模块对象变化 |
| 单删 1：instsimplify | 否 | 七个模块对象变化 |
| 单删 2：correlated-propagation | 否 | 七个模块对象变化 |
| 单删 3：sccp | 是 | 变化片段 IR 的不可达块名字变化 |
| 单删 4：首次 simplifycfg | 是 | 部分 IR 名字变化 |
| 单删 5：loop-deletion | 否 | 五个模块对象变化 |
| 单删 6：最后 simplifycfg | 是 | IR 保留额外前置和出口块，COFF 仍相同 |

随后按原顺序做累积删除，以全部 COFF 相同为筛选条件：删掉步骤 3 后，继续删步骤 4 或 5 均造成五个模块对象变化；继续删步骤 6 则所有对象仍相同，因此得到保留 [0,1,2,4,5] 的五步候选。本轮没有枚举全部 128 个子集，不声称找到了全局最短管线。单项删除成功也不代表可以随意组合。

首次诊断自检失败，原因是工具错误地把 metadata 名称长度写成 22，实际应为 23，导致没有选中动态函数；它没有进入正式比较。修复后先做要求 IR 与 COFF 都相同的保守筛选，未能删掉任何一步；随后明确以完整 COFF 相同来筛选候选，允许 IR 存在可解释差异。三份诊断批次、失败结果及全部变体均保存在 validation/ablation.zip，TimingUsed=false。没有将诊断时间计作后端收益。

## 验证与测量口径

Current 复用冻结的生产编译器，编译器源码指纹与父提交一致；NoLate 使用候选程序集并显式指定 default<O2>，用于衡量晚期修正的剩余成本。NoLate 不是生产候选，动态产物差异完整保留。

正式计时使用两套输入、三方各七个独立进程，每个模块两次预热、五个正式样本。先取每进程中位数，再按组在对数域配对，采用七进程精确 bootstrap：1,716 个加权组合等价于 823,543 个有序重采样。两套、两组比较、六单项及两总体共 32 项声明统一校正。上下界各是单侧家族 95% 界，跨一不代表等效。所有含 GC 的样本都保留。

本轮的运行时控制继续包含冻结的 Rust DLL、真实反汇编和指纹，未重建 Rust。候选的实际对象/DLL 字节相同只支持这些已测产物保持原有运行代码与布局，不证明任意未来程序等效，也不构成新的运行速度、进程内存或完整语言验收。

## 正式测量结果

两套输入分别有 Candidate、Current、NoLate 各七个独立进程；共 42 个正式进程、1,260 个正式样本。33 个共享套件样本和 9 个独立套件样本记录了 GC，全部纳入统计。分析家族含 32 项比较，精确重放 823,543 个有序 bootstrap 重采样。表中范围是分别报告的单侧家族 95% 下/上界，不是双侧区间。

| 输入组 | 比较 | scalar 总体 | dynamic 总体 |
|---|---|---:|---:|
| shared | Candidate/Current | 0.963764 [0.921532, 1.001684] | **0.954852 [0.902390, 0.990330]** |
| independent | Candidate/Current | 1.004655 [0.975535, 1.041444] | 0.991247 [0.949343, 1.020144] |
| shared | Candidate/NoLate | 1.000394 [0.981714, 1.020074] | 1.015348 [0.996899, 1.032047] |
| independent | Candidate/NoLate | 1.016374 [0.993579, 1.040510] | 1.050380 [1.027478, 1.068556] |

shared dynamic 总体的上界低于一，满足预登记的改善条件；全部 Candidate/Current 单项和总体的下界均不高于一，没有确认回退。独立热点总体区间跨一，不能声称该规模也已证明收益。与 NoLate 相比，独立热点动态组仍显著较慢，说明晚期管线仍执行有价值的工作；本候选只删除两项冗余步骤。

shared 的 dynamic-32 相对 Current 为 0.938053 [0.848238, 0.991331]；shared dynamic-1/8 的区间跨一。独立 dynamic-1/8/32 区间都跨一。所有单项和 GC 样本原样保留在 primary，未挑选样本计算结果。

候选减少两项晚期 pass，但没有生成代码差异：两套的十二个后端 COFF 与 Current 完全相同，IR 有差异；三套固定/动态/变化片段 DLL 与 Current 完全相同。真实 C# 编译器和固定 LLVM 诊断入口的十五组候选优化后 IR/COFF 均逐字节相同。Rust 产物和反汇编仍来自冻结批次，没有重建 Rust。这个结果证明本套件的 LLVM 后端调用成本降低，不表示 Rust 的完整编译速度或 Sharpest 全工程构建速度已经达标。

## 证据与结论

正确性覆盖 5,619/5,619 完整测试、127/127 追加专项、26 个原生示例、5,032 个独立边界输出、46,080 个保护页缓冲区案例及 116 份实际堆观察。运行时 DLL 字节与 Current 相同。普通和 Python -O 模式分别通过 49 项证据损坏拒绝检查、四组完整有序 bootstrap 端点复核，并证明有效正 GC 样本不会丢失。归档校验入口：

    py -X utf8 eng/verify-reduced-append-passes.py benchmarks/results/2026-12-25-reduced-append-passes-win-x64 --worktree .

候选按预登记门槛接纳。仅改动 NativeLlvm.cs 的一条管线常量。没有新增运行期计时、目标进程内存、完整构建速度或语言目标达标结论；Rust 仍是语言级运行性能、内存和机器码的主要验收对象。
