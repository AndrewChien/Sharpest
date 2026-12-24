# out 初始化与 Try 工厂：直接对照 Rust Option/Result

日期：2026-12-24。主要参照为 Rust；本轮验证初始化、所有权清理与实际代码生成，没有新增计时或进程内存测量。

## 任务与证据

`benchmarks/out-parameters/Kernels.sp` 使用已有位置的 out 参数。Rust 的 `main.rs` 用 Option 返回标量/Point、Result 返回 Vec<Box<Node>>。两侧完成相同任务，允许正常内联、标量化和分配消除，没有强制 Rust 创建输出槽或执行空值写入。

- scalar：每轮选择 `(seed+17*i)&65535`，低三位为零时失败，否则折叠整数；成功值与失败常数分别累计。
- fields：类似选择，低四位为零时失败，成功时逐字段输出 Point，按相同公式加权累计。
- owned：容量和目标元素数均为 `3+((seed+i)&7)`；按 `((seed+i)>>4)&15` 选择失败位置。工厂分配缓冲区、逐项创建节点，失败释放已构造前缀，成功累加各节点再释放。Sharpest 失败输出合法空 List，Rust 返回 Err。

每个内核的负 rounds 返回 -1。两侧整数计算的低 16 位与回绕语义一致。C# 调用探针先核对输出，Python 再使用任意精度整数独立计算任务结果；它不模拟输出槽或容器状态。两种实现、三个导出、七个 rounds（-1、0、1、2、31、257、4096）、五个 seed（含 int 边界）共 210 个输出通过。

可用下列入口在新目录重建；已有证据拒绝覆盖：

```powershell
pwsh -NoProfile -File eng/out-parameter-codegen.ps1 -OutputDirectory benchmarks/results/my-out-run
py -X utf8 eng/verify-out-parameter-codegen.py benchmarks/results/my-out-run --save
```

保存的批次为 `benchmarks/results/2026-12-24-out-parameters-win-x64/`。`summary.json` 固定 51 项源码/产物指纹；`native/codegen/` 的反汇编与 PE 元数据来自本次实际 Sharpest/Rust DLL。Rust 的 IR、汇编与链接产物来自同一次 rustc 调用；Sharpest 同时保存输入 IR 与优化后 IR。独立验证器核对全部指纹、导出集合、输出组合和优化 IR。

固定 Windows x64、x86-64、O2、无单边 LTO/PGO；Rust 1.98.1 / LLVM 22.1.8、edition 2024、panic=abort；Sharpest LLVM 20.1.2、default<O2>、目标机器 Default（2）。LLVM 版本和优化成本模型不同，不假定指令调度完全相同。

## 实际机器码

范围采用半开区间，不含函数间填充。拥有内核范围包含自身失败终止路径，不包含 allocator 等 helper。

| 导出 | Sharpest RVA / 字节 | Rust RVA / 字节 | 优化后函数内临时存储 |
| --- | --- | --- | --- |
| scalar | 10F0–12DB / 491 B | 1560–174C / 492 B | 双方无 alloca、load/store |
| fields | 12E0–1517 / 567 B | 1000–1248 / 584 B | 双方无 alloca、load/store |
| owned | 1520–1818 / 760 B | 1250–155E / 782 B | Sharpest 无 alloca；Rust 一个 24 B Vec 描述符槽 |

scalar 和 fields 双方都向量化为四个 i32 lane、每次主循环处理八轮，并保留标量尾部。实际机器码无工厂调用或堆分配，out 的输出槽和失败时默认值写入均被消除。双方都需要保存部分非易失 SIMD 寄存器；IR 中没有 alloca 不表示机器码完全不用栈。

owned 双方保留容量缓冲区分配、逐个 4 B 节点分配、失败前缀/成功列表清理。Sharpest 优化后导出内静态 load/store 为 12/2，Rust 为 18/6；这是静态指令数，包含不同展开与清理路径，不能代替动态访存或运行时间。Sharpest 的 out List 描述符和初始化清空被标量化，没有残留输出 alloca；Rust 的 Vec 槽还服务于 push/grow helper。

当前拥有内核双方都保留容量检查及增长路径。对本负载容量足够这一数学事实，没有据此声称生成代码已消除检查。Sharpest 节点分配沿用零初始化的 HeapAlloc helper，Rust 节点使用自己的 allocator；节点是否需要物理清零、allocator/shim 调用与清理中的空指针检查仍是实质差异。Rust 源码没有被迫执行 Sharpest 的这些操作。

整个 DLL `.text` 分别为 2,072 B 和 83,224 B。Rust 包含通用增长/失败报告、CRT 与运行库路径，这个差异只用于辨认保存的产物；不据此推导相同功能应用的部署体积、内存占用或吞吐胜出。本轮也未把 .NET JIT/AOT 当作主要参照。

## 语义与回归

RFC 0022 支持标量、Copy/拥有 struct、唯一 class、数组、List 和拥有迭代器的已有输出位置。所有正常返回（包括 false）都必须输出完整有效值。调用者先求完所有实参并激活独占借用，再清理旧拥有子树，进入被调用方；未初始化位置不读旧值，祖先句柄必须有效。

41 个共用正例对照实际 C#、独立 HIR 资源执行与 native O0/O2；28 项负例覆盖缺失初始化、读前未赋值、零次循环、部分字段、移动后未恢复、只读/别名和返回来源。另有 11 项直接所有权 IR、两项区间失效后的除法溢出 panic，以及现有导出 ABI 拒绝检查。十二条新手写真实堆轨迹在 O0/O2 × 真实/必定搬迁分配器核对调用前释放、再次覆盖、部分拥有值、元素、失败前缀与拥有迭代器，加入原有资源测试的四种组合。

已有十二套 Rust 主对照重建并通过各自原有独立 oracle，共 2,182 个输出；十二对 Sharpest 实际 DLL 的整个 `.text` 与 `.sp` 迁移轮的保存映像逐字节一致。归档复核器还使用各套件保存的 oracle 离线重算这 2,182 个输出。前后映像和比较指纹随本轮 verification 归档。

前两次针对性运行的失败均来自新测试接入：共用 C# 代码不能把 BCL List 索引器直接作为 out，改为 CollectionsMarshal.AsSpan；随后资源观察器要求可导出 Main，改为 public。第三次 169 项全通过。首次完整回归发现一条旧用例仍将合法 out 函数列为“不支持语法”，已改为检查 out 未初始化即正常返回的诊断。第二次完整回归另有一个原生用例在结果核对后的临时目录删除阶段遇到 Windows UnauthorizedAccessException；测试目录清理增加仅 Windows 上的五次短重试，总等待上限 1.55 秒，持续失败仍抛错，不修改或跳过原生语义断言。原始失败记录保留，最终完整回归为 3,979 项通过、0 失败/跳过，二十个原生示例通过，解决方案构建 0 警告/错误。Windows 清理修复另用真实独占文件锁检查：短暂锁在释放后成功删除，持续锁仍抛错；观察分别约 378/1,593 ms，时间仅用于记录测试探针行为。完整日志、TRX、受测程序集和源码快照见本批 verification；`py -X utf8 benchmarks/results/2026-12-24-out-parameters-win-x64/verify.py` 离线复核归档，加 `--worktree` 额外核对本轮现行源码。

当前仍不支持内联 out 声明、丢弃位置、视图句柄输出、Result/Option、可恢复 OOM、用户析构或栈展开。本轮提供普通 Try 失败与初始化基础，语言、完整失败值协议和 Rust 性能/内存验收继续进行；历史较慢负载与完整验收未通过状态保持记录。
