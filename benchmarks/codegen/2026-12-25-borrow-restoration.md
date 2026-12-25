# 同一动态引用移出后的完整写回

日期：2026-12-25。父提交：`7261cc0`。Rust 为运行性能、内存和代码生成主对照。证据目录：`benchmarks/results/2026-12-25-borrow-restoration-win-x64/`。

## 本轮行为与证明边界

此前，多来源 ref 的拥有值移出会使每个候选位置进入“可能已移动”的状态；即使随后通过原 ref 写回，也不能恢复所有候选的确定初始化状态。现在支持以下受限形式：

```csharp
Node a = Make(1);
Node b = Make(7);
ref Node r = ref Choose(ref a, ref b, false);
Node old = r;
r = Make(11);
return a.Value + b.Value + old.Value; // 19
```

写回所指位置与移出位置由同一个已绑定引用确定。被选候选由新值恢复，未选候选保持原值。证明要求独占 loan 的全部候选两两不重叠，移出和写回都针对该 loan 的精确候选根，且移出前的相关叶确定有效。候选可以是两个变量，也可以是同一拥有者的不相交字段。

所有权状态增加 `(loan, owner, leaf)` 静态恢复事实；CFG 汇合取交集。中间对叶的写入、loan 最后使用/显式结束及循环重新执行声明都会销毁对应事实。重复完整移出/写回可以重新建立证明。改变最初的布尔选择变量不影响已经绑定的引用。

不同调用或子别名、out 调用、逐字段修复、只在部分到达路径移出、重叠候选等仍可能被保守拒绝。原有只读、元素来源、初始化与候选冲突检查继续生效；本轮不实现 ref 重新绑定或一般性的来源相关分析。没有新增运行时标志或借用表。

## 语义、资源与回归

20 个共享程序覆盖两侧选择、条件 ref/调用返回、拥有字段/struct、数组/List 句柄、分支、循环重新选择、重复移出恢复、父别名、三个候选、同拥有者不相交字段、参数恢复、恢复后返回引用和移回原值。每例进入实际 C# 行为、独立 HIR 资源和 native O0/O2 四条路径，共 80 个执行实例。

每例另提供手写分配字节、身份和释放顺序，经现有通用缓冲区观察器在 O0/O2、正常/强制搬迁分配器四种组合核对。观察器插桩保留分配副作用，只证明资源语义，不代表优化后程序的实际堆成本。

22 项专门测试包含最小复现、14 条源码负例和 7 项直接所有权 IR/CFG 检查，覆盖分支交集、无关循环、其他 loan 写入、部分写入、循环声明重建和重叠候选。原先两条“同引用移出后完整写回仍拒绝”的负例被新正例替代。

初始最小复现按预期失败；后续 81 项、修正测试夹具 `CS8752` 后的 177 项及 118 项资源专项通过。这些筛选批次发生在第 20 个 selector 变化案例加入前；最终完整门禁覆盖全部 20 个案例。

第一次完整门禁和独立 StackProbeTests 都发生测试宿主栈溢出。栈叠加连续表达式降低和嵌套 VariantTypeSymbol.IsCopy 查询。单独 VariantNicheTests 35 项通过，原始 254/255 层构造/Unwrap 表达式仍能复现，因此将连续 HirVariant/HirVariantUnwrap 链改为迭代降低，保持最内层先求值、临时值编号和清理顺序。未修改类型语义、测试深度或测试宿主栈配置。原始深表达式/niche/借用恢复 71 项专项随后全部通过；失败日志和 TRX 原样保存。

最终串行 Release 门禁通过锁定还原、零警告/错误构建、6,228 项测试（零失败、零跳过）及 26 个原生示例。169 项源码/配置/资源/程序集指纹与工作区、快照匹配，30 项 Rust 主对照的编译器/配置快照一致；20 个新案例的 80 项四路记录、22 项专门测试和四种观察组合逐项核对。最终完整门禁记录与独立计数见 `verification/final/` 和 `verification/result.json`；前一组失败输入位于 `verification/sources/`、`tested-inputs.json`。两组输入分别冻结，最终编译器重新生成了 `primary-final/`，未覆盖早期 `primary/`。

## Rust 主对照

新 `restore` 内核每轮在两个 4 B Node 中选择一个，移出旧值并通过原 ref 写入 `(17 * old.Value + i) & 65535`，最后返回两个 Node 值的异或。Rust 用安全的 `std::mem::replace` 完成等价正常路径替换，不在安全引用中暂存未初始化 Box。分配失败恢复和用户析构不在本实验范围；源级分配与标量求值顺序差异见负载 README。

固定 Windows x64、x86-64、Sharpest LLVM 20.1.2、Rust 1.98.1 / LLVM 22.1.8，O0/O2、无 LTO/PGO。count 为 -1、0、1、2、31、257、4096，seed 为 int.MinValue、-17、0、7、int.MaxValue。最终批次独立核对 140 输出、72 项指纹，并保存实际 DLL、Sharpest 前后 IR、Rust IR/汇编及双方 DLL 的反汇编。Rust 两种配置的 linker stdout warning 完整保留。

| 优化后 restore | Sharpest | Rust |
| --- | --- | --- |
| alloca 指令 | 0 | 0 |
| load / store 指令 | 3 / 3 | 3 / 3 |
| 初始拥有节点 | 两次分配 | 两次分配 |
| 每轮保留路径 | 一次新分配、一次旧值释放 | 一次新分配、一次旧值释放 |
| 最终清理 | 两个当前节点 | 两个当前节点 |

Sharpest 使用两个指针 phi 和 select 保存当前句柄，Rust 同样使用当前句柄及选择路径；双方均不需要运行时恢复标志。分配器 shim、零初始化、错误路径和寄存器分配仍不同，不要求反汇编逐条相同。

Sharpest 发布 DLL 整个 `.text` 为 256 B，Rust 为 81,320 B，后者包含 CRT/allocator 等代码；这两个段大小不等于热点大小、部署闭包或进程内存，也不作速度结论。修复深表达式降低前后的双方 dev/release `.text` 和导出 RVA 均相同。另用最终编译器重建旧 scalar/fields/owned 三内核，210 输出通过；双方各自的 `.text` 和导出 RVA 与条件 ref 父轮相同。

普通 Python 与 `-O` 都通过最终证据复核，并拒绝 16 类损坏副本，包括同时伪造 Actual/Expected、缺失/重复/意外输入、错误工具链/范围、缺少反汇编、指纹/映像不匹配和伪造 PE。

## 范围与复核

本轮新增语言可用性和代码生成证据，没有新增计时、实际堆调用或进程内存测量。已有动态选择计时和 6 MiB 存活集合证据保持其原有范围。整体 Rust 性能/内存、构建速度及快于有 GC 对照的目标均仍未验收。

```powershell
py -X utf8 benchmarks/results/2026-12-25-borrow-restoration-win-x64/verification/verify.py
py -X utf8 eng/verify-borrow-restoration.py benchmarks/results/2026-12-25-borrow-restoration-win-x64/primary-final
py -X utf8 eng/check-borrow-restoration.py benchmarks/results/2026-12-25-borrow-restoration-win-x64/primary-final
py -X utf8 -O eng/check-borrow-restoration.py benchmarks/results/2026-12-25-borrow-restoration-win-x64/primary-final
py -X utf8 eng/verify-multi-source-borrows.py benchmarks/results/2026-12-25-borrow-restoration-win-x64/existing-kernels
```
