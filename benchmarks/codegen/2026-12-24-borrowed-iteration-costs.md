# 借用遍历计时补证：Rust 主对照与未采用实验

日期：2026-12-24。Rust 是性能、内存与实际生成代码的主对照，本轮没有 .NET JIT/NativeAOT 目标程序。C# 只用于已有功能 oracle 和调用原生 DLL 的宿主。**本轮完成测量与候选取舍，没有提交新的编译器优化，也没有完成全语言性能/内存验收。**

## 测量对象与来源

主批次为 `benchmarks/results/2026-12-24-borrowed-iteration-costs-win-x64`，编译器源码与提交 `43cfe5a248cc9f2876a9e14172bfc1a78950918f` 相同。新生成 Sharpest DLL 的全部 .text 与该提交的 borrowed-iteration-final 批次逐字节相同。三个实现都使用同一组 count/seed 和算法，允许正常优化：

- Sharpest：RFC 0021 当前实现，仅编译器私有遍历索引免重复边界检查。
- Rust：Box 切片/Vec 的 iter/iter_mut，使用同一负载源码。
- BeforeBounds：RFC 0021 最初保留合成元素检查的 Sharpest 真实产物，用于核对移除检查及向量化决策变化的成本。它是历史 Sharpest 辅助对照，Rust 仍是主基线。before/ 保存其完整源码、IR、DLL、反汇编、输出和来源指纹。

integers 包括数组分配、ref foreach 填充、普通遍历模归约和释放；mutate 包括带三个备用槽的 Point List 构造、后 3/4 视图 ref 修改、ref readonly 求和与释放；nodes 包括逐项分配 Leaf、List 构造、借用遍历提前退出、再次读取原集合与清理。因此表中结果是整个调用的耗时，不能把收益全归给某个循环或借用检查。

固定 Windows x64 MSVC、x86-64 CPU、空额外特性、O2、无 LTO/PGO；Sharpest LLVM 20.1.2，Rust 1.98.1/LLVM 22.1.8。双方优化器、运行库和 allocator 不相同。采集后读取的主机 CPU 为 Intel Core i9-9900，8 核/16 线程；没有锁频或多机器复验，环境时间偏移以原始 ISO 记录为准。不能把相同名义 O2 视为同一优化管线。

## 采样与逐项输出核验

每个进程只加载一个实现。共七个连续时间块，每块依次启动三个独立进程，并按 Sharpest/Rust/BeforeBounds、Rust/BeforeBounds/Sharpest、BeforeBounds/Sharpest/Rust 轮换顺序，累计 21 个进程。每案例先 warmup 十次，之后十五个样本；样本 seed 为 7+13×index，六案例顺序按固定随机种子交错。计时期间没有同时运行构建或回归测试。

257/65,536 元素的 integers 和 mutate 每批调用 8,192/64 次；257/4,096 元素的 nodes 每批调用 128/8 次。计时包含 native 分配/计算/释放、FFI 调用和输出数组存储；DLL 加载、warmup、正确性核对、Base64 编码、压缩、I/O 与进程启动不计入。21 个宿主均报告 .NET 11.0.0、X64 和 10,000,000 Hz Stopwatch 频率；编译器宿主仍按工程使用 .NET 10。宿主 .NET 的调度和 GC 仍可能影响计时；本轮没有尝试扣除它们，也不将这个宿主视为 .NET 目标程序性能基线。

全部 **5,244,120 个计时输出**以 little endian i32 数组→Base64→gzip JSON 保存，由独立 Python 整数 oracle 解码逐项核对，没有以总和/校验和替代逐项检查。每个案例先求每进程十五样本中位数，再求七对进程中位耗时比的几何均值。统计使用固定种子的 20,000 次按时间块成对 bootstrap；六案例×两个对照共十二比较做 Bonferroni 单侧 95% 校正。下表分别列下界/上界，它们不是一个双侧 95% 区间；七时间块的 bootstrap 仅作本机探索，不是跨机器验收保证。输出、DLL 指纹、PID、样本覆盖和顺序均独立复核。

## Rust 主结果

耗时为七个进程各自中位耗时的中位数，单位 µs/调用；比值为上述成对几何均值，因此不一定等于两列汇总耗时直接相除。比值小于 1 表示 Sharpest 耗时更少。

| 案例 | Count | Sharpest µs | Rust µs | Sharpest/Rust | 校正单侧下界 | 校正单侧上界 |
|---|---:|---:|---:|---:|---:|---:|
| integers | 257 | 0.1448 | 0.1377 | 1.04817 | 1.02666 | 1.06389 |
| integers | 65,536 | 26.7281 | 25.0094 | 1.07174 | 1.05849 | 1.08605 |
| mutate | 257 | 0.3362 | 0.4289 | 0.78979 | 0.77646 | 0.80422 |
| mutate | 65,536 | 74.6703 | 102.7984 | 0.73161 | 0.72262 | 0.74381 |
| nodes | 257 | 10.9609 | 12.1594 | 0.94678 | 0.89458 | 1.01419 |
| nodes | 4,096 | 166.5750 | 170.2000 | 0.97778 | 0.96050 | 0.99491 |

integers 两个规模分别慢 Rust 约 4.8%/7.2%，是本批明确保留的差距。mutate 两项较快，nodes 4,096 项小幅较快；nodes 257 的上界跨过 1，不能声称已经确认胜过 Rust。不同案例没有合成为完整语言的胜出比例或发布达标结论。

与保留检查的旧 Sharpest 比较：

| 案例 | Count | 当前/BeforeBounds | 校正单侧下界 | 校正单侧上界 |
|---|---:|---:|---:|---:|
| integers | 257 | 1.00377 | 0.99295 | 1.01458 |
| integers | 65,536 | 1.00521 | 0.99328 | 1.01701 |
| mutate | 257 | 0.99604 | 0.98003 | 1.00614 |
| mutate | 65,536 | 0.98954 | 0.97839 | 0.99847 |
| nodes | 257 | 0.94633 | 0.91265 | 0.97713 |
| nodes | 4,096 | 0.99075 | 0.97750 | 1.00341 |

本批没有确认移除重复检查后的性能回退。mutate 大规模约少耗时 1.05%，nodes 257 约少耗时 5.37%；其他项不能宣称确认提速。“没有确认回退”也不是正式非劣性保证，尤其不能推广到未测数据和环境。此前 Point 修改循环的向量 IR 消失，没有在本批表现为对应的端到端回退。

## 直接对齐 Rust 实际代码的发现

本批保存两方实际被测 DLL 的反汇编，并从 PE .pdata 读取三个导出的真实函数范围。当前 Sharpest/Rust 的 integers、mutate、nodes 函数分别为 371/425 B、528/376 B、370/495 B，包含函数内失败块，不含独立 helper。代码大小不能充当耗时或堆占用的代理。

整数填充两方均有向量化；归约主体 Sharpest 每轮四项累加后截断，Rust 每轮八项累加后截断。当前 Sharpest 归约主体在真实 DLL 的 0x1210–0x122D，Rust 见对应 disasm/IR；后者以指针递推。循环展开、地址递推、前后置工作和 allocator 均可能贡献差距，本轮没有把 4.8%–7.2% 全部归因于单个因素，也没有硬编码八次展开或修改负载迎合结果。

尝试了五个降级候选，每批均保存完整源码、真实产物、IR、反汇编及 210 输出/57 指纹：

| 目录后缀 | 改动 | integers/mutate/nodes 函数 B | 决定 |
|---|---|---|---|
| borrowed-inbounds-win-x64 | 仅已证明有效的合成元素 GEP 加 inbounds | 371/528/370 | .text 与主版本逐字节相同；撤回 |
| borrowed-counted-win-x64 | 私有索引循环退出改为 != length | 355/528/498 | 单进程试采样无明确收益，nodes 代码膨胀；撤回 |
| borrowed-assume-win-x64 | 给私有索引补 index<count 假设 | 371/525/357 | 机器码变化，单进程无明确收益；撤回 |
| borrowed-cursor-fixed-win-x64 | LIR/LLVM 改为指针/end 游标 | 304/318/402 | 归约丢失展开，试采样不支持采用；撤回 |
| borrowed-cursor-inbounds-win-x64 | 游标 end GEP 也携带 inbounds | 304/318/402 | 实际 DLL 与上一候选完全相同；撤回 |

以上目录均带 `2026-12-24-` 前缀。八份单进程试采样原始记录与准确 DLL 来源见主批次 experiments/manifest.json，逐项复核其计时输出；它们顺序执行、每项五样本，没有正式配对/随机化的多进程比较，只用于候选筛选，不加入主统计家族。游标版 integers 65,536 的试采样中位值约 37 µs，已有版试采样约 28 µs；两个值不是正式 A/B 提速/回退区间。较小的候选函数仍可生成更慢代码。本轮最终编译器源码与 43cfe5a 相同，候选内容仅作为实验快照保留。

## 验证、限制和下一步

主批次与五个候选共核对 1,260 个边界输出，另核验 5,244,120 个正式计时输出、665,920 个试采样输出、源码/产物指纹和 PE 函数范围。分析器增加十二项证据篡改回归，包括保持总和的双输出错误、错误 DLL、重复/缺失样本、错 seed/批量/进程身份、非正耗时及顺序篡改。

完整回归首跑有一项测试在清理 failed.exe 时遇到 Windows 拒绝访问，原始日志/TRX 保留；没有改动该测试或加入忽略失败规则。随后完整重跑 3,795 项通过、0 失败/跳过，十九个原生示例全部通过；verification/ 中的最终日志/TRX 及 verify.py 核对这一结果。CLI/测试二进制、源码、十九个原生示例和当前 Git 来源均归档，不以候选的功能抽样替代正式编译器验证。

本轮没有新增进程内存测量。16 B 视图、4/8 B 元素步长和零额外视图分配仍只是布局/逻辑资源事实，不能替代 allocator 元数据、保留页、峰值与工作集。历史 Copy struct 约慢 Rust 6.7%、借用递归约慢 6.5% 的缺口继续保留；没有新增“总体达到 Rust”或“任意程序快于 GC”的结论。

下一步继续以 Rust 为主对照缩小整数归约差距，并建设可恢复失败值协议，为真实集合构造、共享图和迁移模块提供基础。候选须同时通过语义/资源/边界验证、真实生成代码检查和独立计时；不以函数更短或出现 SIMD 作为采用条件。

## 复核与重新采集

```powershell
# 离线核验归档结果、所有输出、统计和未采用实验
py -X utf8 benchmarks/results/2026-12-24-borrowed-iteration-costs-win-x64/verify.py
py -X utf8 eng/test-borrowed-iteration-analysis.py

# 独立新批次：先构建并核验 Rust 主对照，再采样，最后分析
./eng/borrowed-iteration-codegen.ps1 -OutputDirectory benchmarks/results/my-borrowed-costs
py -X utf8 eng/verify-borrowed-iteration-codegen.py benchmarks/results/my-borrowed-costs --save
./eng/measure-borrowed-iteration.ps1 -InputDirectory benchmarks/results/my-borrowed-costs
py -X utf8 eng/analyze-borrowed-iteration.py benchmarks/results/my-borrowed-costs
```

采样驱动现在可自动复制固定历史 BeforeBounds 批次并记录来源，已有归档目录不会覆盖。正式采样当时使用的原始驱动保留在 process-sampling/，采样后的便利改动另按当前工作区源码归档。所有原始记录保持不可覆盖。
