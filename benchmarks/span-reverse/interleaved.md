# 固定小批次镜像反转计时

这是与[原镜像协议](README.md#镜像计时与-aa-资格)并存的实验入口。完整任务、84项输入、Rust `slice::reverse` 主对照和统计门槛沿用原协议；改变的是三方调用的交错粒度。历史失败保留，不能用新结果改写旧批次。

先用两个实际 CLI 分别运行 `study.py prepare`，取得父版、候选和 Rust 库，并完成普通／`-O`完整值与资源复核。采样前还须冻结候选源码、工具链、所有采用条件和保护范围；Copy 反转候选要求拥有元素反转、Fill 和 CSV 对照的完整 O0／O2 DLL、全部 IR、输入和实际堆记录保持一致。完整语言门禁也是最终采用条件。

从根目录执行，输出目录必须不存在：

```powershell
rustc benchmarks/span-reverse/interleaved-host.rs --edition=2024 -C opt-level=3 -C panic=abort -C target-cpu=x86-64 -o artifacts/reverse-interleaved-host.exe
py -B -X utf8 benchmarks/span-reverse/interleaved.py calibrate artifacts/reverse-before/sharpest-o2.dll artifacts/reverse-before/rust_o2.dll artifacts/reverse-interleaved-host.exe artifacts/reverse-interleaved-aa
py -B -X utf8 benchmarks/span-reverse/interleaved.py verify-calibration artifacts/reverse-interleaved-aa
py -B -O -X utf8 benchmarks/span-reverse/interleaved.py verify-calibration artifacts/reverse-interleaved-aa
# 仅在 calibrated=true 且额外保护条件全部通过时：
py -B -X utf8 benchmarks/span-reverse/interleaved.py run artifacts/reverse-before/sharpest-o2.dll artifacts/reverse-after/sharpest-o2.dll artifacts/reverse-before/rust_o2.dll artifacts/reverse-interleaved-host.exe artifacts/reverse-interleaved-aa artifacts/reverse-interleaved-timing
py -B -X utf8 benchmarks/span-reverse/interleaved.py verify artifacts/reverse-interleaved-timing
py -B -O -X utf8 benchmarks/span-reverse/interleaved.py verify artifacts/reverse-interleaved-timing
```

`verify-calibration`／`verify`成功退出表示证据完整；仍须读取 `calibrated`、全部 `calibration_failures`／`acceptance_failures`。失败 A/A 禁止候选计时。每个比较只采一个固定批次，不删除样本、不重采以求通过。正式采样时停止并行构建、测试和堆观察。

## 调用与时钟

每项的总 Calls 与原协议相同。预先固定 `chunk = clamp(262144 / max(length, 1), 4, 4096)`；最后一个小批次保留真实余数。每个 case／pair 先随机确定三方顺序；每个小批次紧接着执行该顺序及其逆序，分别填入六个输出缓冲区。七独立进程、八组镜像、十六样本、八预热和 CPU2／mask4 不变。

主要耗时是每侧／每轮的全部 QPC 小区间之和。记录每个区间的真实持续时间及其前面的间隔，复核完整时钟线与外层起止时刻完全相合；所有区间必须为正，全部纳入统计。间隔、校验和 RLE 序列化在计时外，计时器成本不扣除。粗粒度线程／进程 CPU 时间只作诊断。

六个预分配 int32 输出缓冲区各容纳 max(Calls) 个返回，物理位置按 case／pair／process 轮转。每组前将有效前缀填为 `~Expected`，六侧全部完成后才逐项校验并无损 RLE 保存。每次 kernel 调用仍包含完整分配、初始化、中间视图反转、全字段／哨兵消费和释放，未把 kernel 换成只测交换的微操作。

## 统计与解释范围

先对镜像两轮的成对 log 比率取均值，在每进程八组中取中位数，再对七进程求几何平均。继续使用原有1716个多项式组合、权重总和 `7^7`，每个比较／尾部的单侧 alpha 为 `0.05/87`；不宣称跨比较的联合覆盖。87项家族包含84单项与all／target／control三个聚合。

A/A 的全部区间必须位于 `[1/1.03, 1.03]` 内，且 `upper/lower <= 1.03`。候选的全部 after/before 单项及聚合上界须不超过1.03且宽度比不超过1.03，target聚合须严格改善；全部target after/Rust单项及聚合上界须不超过1.10。

小批次切换会改变指令缓存、输出缓冲区和分配器的执行环境。本协议测得的是固定交错方式下完整调用的耗时之和，不能把它等同于孤立运行的长批次、程序端到端 wall time或所有工作负载。它不证明整体语言性能、进程总内存、GC竞争或编译速度。新协议先接受自身A/A检验，不预设能解决原有校准失败的原因。

首次正式批次未通过全部A/A条件，未进行候选计时，生产后端已恢复父版；完整结果见[反转交错采样](../../docs/2026-12-27-反转交错采样.md)。[Copy专用两半候选](copy-halves.candidate.patch)仅保存实验输入，使用零上下文补丁格式，可用 `git apply --check --unidiff-zero benchmarks/span-reverse/copy-halves.candidate.patch` 检查适用性；它不属于生产后端，也未获得性能采用资格。
