# 可空释放展开后的控制流清理实验

第237轮容量证明候选因空输入及控制项退步被拒绝，生产编译器已恢复。本实验不采用该候选、不重测其资格或候选批次。当前实际IR显示主要O2优化后才通过always-inline展开可空drop，随后没有控制流清理；空集合外层循环仍存活。寄存器保存、布局和调度等也可能影响时序，不把静态结构当作唯一根因。

本轮只考虑在晚期drop展开之后做有界的LLVM函数控制流清理，优先使用已有循环unswitch／指令简化／条件传播／CFG简化／无效循环删除机制。保持drop实际释放、分配与拥有语义，不启用容量证明、不修改任务源码或Rust。新资格通过后才实施；先审查实际变化范围，再跑完整语言／值／真实资源门禁；之后只跑一批候选。失败保存证据并恢复，不重采到通过。

`late_drop.py`组合既有`interleaved.py`，不改动其八份冻结源码、原生宿主、32项完整输入、Calls、7进程、8预热、12逻辑样本、CPU2、全部块／值校验及统计。新的外层目录冻结本工具、测试、本文及原八份依赖；仓库、冻结和独立归档均可回放。原family35的所有判据保持，包括所有after/before上界≤1.03、非空target上界<1、after/Rust的all上界≤1.10及全部Rust异常标记。控制代码若变化须逐项审查，不豁免控制时序。

另外固定empty聚合：四导出×两seed的全部八个width=0案例，等权案例、进程内原统计、七进程log观测、原精确1,716组成／7^7权重bootstrap；使用每尾alpha=.05/35，作为单独singleton比较，不声称与原family35联合覆盖。新A/A要求全部原条件及empty区间位于[1/1.03,1.03]；候选另须empty after/before上界<1。最短逻辑角色服务和仍须≥5ms，短块全保留。任何原条件失败仍拒绝，空路径收益不覆盖非空退步。

外层`run`先重放独立资格，在创建输出前拒绝smoke或失败；内层继续固定准确before／Rust／宿主字节和时序先后。verify核对外层与内层复制的是同一资格。普通与-O报告须逐字节相同。所有过程、完整源码快照和二进制留在Git之外；正常克隆运行新任务不依赖历史产物。

```powershell
py -B -X utf8 -m unittest discover -s benchmarks/list-fill -p 'test_*.py'
py -B -X utf8 -O -m unittest discover -s benchmarks/list-fill -p 'test_*.py'
rustc --edition 2024 -C opt-level=3 -C panic=abort -C codegen-units=1 benchmarks/list-fill/interleaved-host.rs -o artifacts/late-drop-host.exe
py -B -X utf8 benchmarks/list-fill/late_drop.py qualify <baseline.dll> <rust.dll> artifacts/late-drop-host.exe <new-aa-directory>
py -B -X utf8 benchmarks/list-fill/late_drop.py verify <aa-directory>
py -B -X utf8 benchmarks/list-fill/late_drop.py run <passing-aa-directory> <candidate.dll> <new-candidate-directory>
```

本实验服务时间仍是32块之和，不是连续长窗口或包含间隔的整组吞吐；不据此验收总RSS、GC、部署或构建速度。两方完整任务、Rust主基线及请求内存边界保持。
