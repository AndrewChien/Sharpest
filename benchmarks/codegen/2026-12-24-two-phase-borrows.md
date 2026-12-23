# ref 两阶段借用：Rust 主对照

日期：2026-12-24。范围：代码生成与正确性；本轮没有计时或进程内存测量，完整性能/内存验收保持未完成。

## 等价任务与产物

`benchmarks/two-phase-borrows/Kernels.cs` 包含 scalar、copy、owned 三个循环。前者在保留 ref int 后读取旧值并更新；后两者先通过 in 读取两个字段，再分别通过 ref Copy struct/ref 唯一 Node 更新。Rust 对应 &i32/&Point/&Node、&mut i32/&mut Point/&mut Box<Node>。Rust 显式先计算快照再建立 &mut，保持读取发生在独占调用之前。

双方 Windows x64、x86-64、O2、不额外启用 LTO/PGO，均允许普通内联、标量替换和分配消除，没有单边 black_box 或强制分配。Sharpest 使用 LLVM 20.1.2，Rust 1.98.1 使用 LLVM 22.1.8；版本、优化管线、目标特性、成本模型及运行库差异仍存在。owned 在逻辑上各构造一个 8 B Node，但正常优化可以完全消除实际分配。

主要证据保存在 `benchmarks/results/2026-12-24-two-phase-borrows-win-x64-verified`，实际 DLL、优化前后 IR、反汇编和 PE 元数据在同名 `artifacts/two-phase-borrows` 目录。最初的 `2026-12-24-two-phase-borrows-win-x64` 试跑也保留；后续批次增加 CLI 驱动源码快照与优化 IR 的自动统计，没有覆盖试跑数据。

辅助版 explicit.cs 由脚本把每个 staged 调用展开为显式局部快照，用来检查新语法是否增加代码。它属于 Sharpest 内部比较，Rust 始终是外部主对照。

```powershell
pwsh -NoProfile -File eng/two-phase-codegen.ps1
py eng/verify-two-phase-codegen.py benchmarks/results/2026-12-24-two-phase-borrows-win-x64-verified
```

核验器默认只读；--save 只能创建新的报告，不能覆盖已有证据。各方 3 个内核 × 7 个 rounds 边界 × 5 个 seed 边界，共 315 个输出逐项保存。Python 用独立无界整数递推重算全部输出，检查身份/输入集合不缺项或重复，并验证源码/产物/输出指纹、实际被反汇编 DLL、PE .text 与导出、优化 IR 中的内存操作和调用目标。

## 实际机器码与存储

| 内核 | Sharpest 函数范围（RVA，右端不含）/字节 | Rust 函数范围/字节 | 共同特征与保留差异 |
| --- | --- | --- | --- |
| scalar | 1000–1064 / 100 B | 11F0–1258 / 104 B | 主循环展开四次并合并递推；无调用、栈槽或堆分配，入口分支与余数循环调度不同 |
| copy | 1070–119F / 303 B | 1000–112F / 303 B | 主循环展开四次，保存六个寄存器；无聚合内存访问，指令顺序和部分寄存器分配不同 |
| owned | 11A0–124F / 175 B | 1130–11EE / 190 B | 主循环展开两次，均消除对象堆分配；Rust 入口仍调用一个函数体仅 ret 的 allocator shim，并保存两个寄存器、保留 40 B 调用栈空间 |

Rust copy/owned 范围由 PE .pdata 对照反汇编。Sharpest 三个函数及 Rust scalar 没有对应 .pdata 范围，使用导出 RVA、所有函数内返回以及下一个入口/节结束核对最后一个 ret 的右端，排除函数间对齐填充。函数范围只覆盖表中内核，不含额外 helper、CRT 启动或部署依赖；字节较少不能推导运行更快或总程序更小。

双方三个优化热点的 load/store/alloca 指令数均为零。Sharpest 三项无剩余 call；Rust scalar/copy 的 llvm.assume 不产生机器码，owned 除 assume 外仍调用 `__rust_no_alloc_shim_is_unstable_v2`，实际 helper 为 ret。该调用不是堆分配，不应把它计为实际存活对象或 payload。反汇编中的寄存器保存与调用栈空间也不能混入堆 payload。

Sharpest staged/explicit 两个实际 DLL 的 `.text` 虚拟大小均为 **591 B**、内容逐字节相同，三个导出 RVA 相同。.text SHA-256：`1AA4CE2AFCAC03BE1C656647B0481B2E7E0B53A99024D8BB57DD51479FAF4649`。这验证的是这三个内核中语法展开没有额外运行时代价，不意味着 Sharpest/Rust 的机器码相同，或整个语言都已达到 Rust 性能。

Rust 实际 DLL 的 .text 还包含 CRT 初始化和其他运行支持，不能把整节与 Sharpest 591 B 直接当作等价部署闭包的体积比赛。本轮没有存活堆、allocator 碎片、进程工作集、耗时、吞吐或尾延迟结论。之前 Copy struct 约慢 Rust 6.7%、borrowed 递归多进程约慢 6.5% 的证据继续保留，不因本轮函数较小或无分配而改写。

## 语义回归

完整 `eng/verify.ps1` 构建 0 警告/错误，1,484 项测试通过、0 失败/跳过，八个原生示例通过。新增 29 个源码正例在 C# 输出、HIR 资源、native O0/O2 共同执行；两个 native 资源观察测试各自覆盖 198 个共用程序和四个原有对象基准小输入，核对实际指针身份、释放成功、事件顺序、累计与峰值 payload 和最终归零。

另有 18 个调用冲突负例、完整初始化检查、手写临时对象/替换释放次序，以及 35 项直接 Ownership IR 阶段、CFG 合并与回边检查。完整语义和未实现范围见 RFC 0009。测试与本轮代码生成证据不替代完整借用健全性评审。
