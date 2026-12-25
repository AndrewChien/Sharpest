# 多来源借用返回：分支选择的实际调用

日期：2026-12-25。父提交：`e9cded5`。Rust 是性能、内存和生成代码的主要对照；本轮完成语义与代码生成验证，没有新增时序或进程内存结论。

## 本轮实现

RFC 0037 的多候选返回函数现在可以实际调用。函数可以按分支从不同 `in`/`ref`/Span 输入或同一输入的不同固定字段返回借用，支持别名、嵌套调用、单来源函数转发多来源实参和有锚点的参数交换递归。结果保留被执行分支的真实指针或视图头；所有候选路径和父借用用于静态检查。

一个运行时借用对应一个包含全部可能来源的 loan。权限冲突、两阶段激活、父借用链和循环活跃性均检查全部候选。同一 loan 内的重叠来源不与自身冲突，独立实参之间仍须满足原有借用规则。即使选择器是常量，也保留完整返回契约。

通过动态来源移出拥有值时，每个候选都可能失效；动态赋值或 out 调用只会写实际选中的位置，不能将所有候选认定为已恢复。所有权状态保留旧状态与可能的新状态，确定赋值取各候选保证写入的交集。区间分析使全部可能写入的根失效，多候选读取不使用代表根的数值范围。当前分析可能拒绝依赖来源相关性才能证明安全的恢复程序。

数组元素来源经过单来源和多来源返回后仍保留，包括普通根与数组元素混合的候选。元素字段可通过真实地址读写，拥有元素的移出继续拒绝。条件 ref 表达式、ref 局部重新绑定、来源相关性细化、跨包契约和完整健全性验收尚未完成。

## 语义回归

38 个共享程序分别通过 C# 行为对照、独立 HIR 资源执行和 native O0/O2 执行，共 152 个测试实例；38 个案例另接入现有通用缓冲区观察器：20 个分配案例使用手写的字节数/身份/释放顺序轨迹，其余 18 个要求空轨迹。观察插桩会使分配具有可见副作用，只用于核对所有权和清理，不代表未插桩产物的分配消除或内存表现。它们覆盖分支两侧、字段、readonly、父借用、循环最后使用、单次求值、拥有值替换/移出、数组/List 句柄、Span 切片、混合元素来源、out 以及带负数的余数优化回归。C# 在此用于迁移行为核对。

来源冲突、未初始化、临时逃逸、readonly 绕过、拥有元素移出及不正确的动态恢复均有负例。直接所有权 IR 测试检查非首候选父借用的权限和活跃性、隐藏的父环、分支/回边活跃性、条件初始化及同组重叠路径。最终专项 344 项通过，包含既有 class 观察回归及通用缓冲区四种观察组合。最终完整 Release 门禁通过 5,942 项测试（零失败、零跳过）、26 个原生示例，构建零警告/错误；86 项测试输入和程序集指纹、37 项主对照源码快照匹配。完整计数与归档指纹见本批 `verification/result.json`。

首次完整门禁发现单来源数组元素经调用后丢失元素标记的回退；该尝试已停止，失败日志保留。修复保留物理 origin，只合并其来源集合，并增加两种候选顺序的混合根/元素正负例。早期专项中的错误期望值和不符合既有借用规则的正例已修正，失败 TRX 同样保留。随后完整门禁的堆事件观察发现新增样例 Main 默认私有，不能导出 DLL；修正共享样例为 public 入口后重跑，未放宽生产导出规则。其后专项发现 class 专用观察器按大小误识别数组，因此将新案例接入现有通用缓冲区观察器，以手写字节/身份轨迹核对，失败记录保留。

## Rust 主对照

最终冻结目录：`benchmarks/results/2026-12-25-multi-source-borrow-calls-win-x64/primary-multi-source-calls-verified-ir/`。

`benchmarks/multi-source-borrows/Kernels.sp` 与 `main.rs` 使用相同 C ABI `(int rounds, int seed) -> int`，每轮按循环索引的奇偶选择不同来源并更新选中值：

```text
a = seed & 65535; b = 3
偶数轮：a = (17*a + i) & 65535
奇数轮：b = (17*b + i) & 65535
返回 a ^ b
```

三个导出分别选择两个标量、同一结构体的两个字段、两个拥有对象句柄。Rust 对应 `&mut i32`、字段借用和 `&mut Box<Node>`，多输入返回显式使用共同生命周期。两个实现均可正常内联和消除分配，没有为比较人为禁用任一侧的优化。

目标固定 Windows x64、x86-64、O2，无 LTO/PGO。Sharpest LLVM 为 20.1.2，Rust 1.98.1 使用 LLVM 22.1.8；同名 O2 不代表相同优化管线。两个实现、三个导出、七种 rounds（含 -1、0 和 4096）、五种 seed（含 int 两端）共 210 个输出，通过 Python 任意精度整数独立 oracle；55 项源码、产物和输出指纹通过核对。

| 优化后导出 IR | Sharpest alloca/load/store | Rust alloca/load/store | 调用观察 |
| --- | --- | --- | --- |
| scalar | 0/0/0 | 0/0/0 | Sharpest 无调用；Rust 有 llvm.assume |
| fields | 0/0/0 | 0/0/0 | Sharpest 无调用；Rust 有 llvm.assume |
| owned | 0/5/5 | 0/5/5 | 双方均保留两次分配和两次释放路径，Rust 另有 shim 和分配失败路径 |

旧共享统计器使用单词匹配，误把 Rust scalar 的 `%spec.store.select.epil` 名称计为两条 store。本轮专用验证器改为只识别指令行的操作码，加入变量名/注释/块标签回归；最终重新生成的双方 .text 与修正前各自字节完全一致。上述是静态 IR 指令数，不是运行时访存次数。实际 DLL 的双方反汇编、PE 导出、优化前后 LLVM 和 Rust 汇编均已归档。Sharpest scalar/fields 生成寄存器递推与两轮展开；owned 的最终机器码保留真实分配/释放调用和选中地址的读写。没有仅按指令数判定速度。

Sharpest/Rust 整个 `.text` 虚拟大小为 590/81,608 B；Rust 段包含 CRT 和 helper，不能将它作为应用体积、部署闭包或内存优劣。Sharpest `.text` SHA-256 为 `DBDFC1ED71652682079ACC0C8B043DB52F4023F424D753BC94619F13FE3DE6B1`，Rust 为 `D4993A67E84517B160611FE81ADDBA7EFE53DA7D4B3515777271B8C445FF9FB2`。

验证器还拒绝五种破坏：同步改写 Actual/Expected 并重算指纹、重复输出、修改 DLL、替换反汇编 manifest 的 DLL 绑定并重算指纹、删除真实指针返回并重算指纹。最终重跑记录见 `verification/final-verifier-checks.json`，包含变量名、注释和块标签中的伪操作码回归。

早期 `primary-multi-source-calls/` 生成于元素来源修复之前，其内核输出正确也不能替代最终编译器的回归验收。中间 `primary-multi-source-calls-final/` 已包含元素来源修复，但其报告中的 Rust scalar store=2 是旧统计器误计，没有验收效力。三批均原样保留，以 `primary-multi-source-calls-verified-ir/` 为本轮主对照。

## 复现

在配置好仓库工具链后使用全新目录名：

```powershell
./eng/multi-source-borrow-codegen.ps1 -OutputDirectory benchmarks/results/<unique-directory>
py eng/verify-multi-source-borrows.py benchmarks/results/<unique-directory> --save
./eng/verify.ps1 -Configuration Release
```

已有证据可离线核对，不加 `--save` 避免覆盖归档：

```powershell
py eng/verify-multi-source-borrows.py benchmarks/results/2026-12-25-multi-source-borrow-calls-win-x64/primary-multi-source-calls-final
```

下一步继续条件 ref 表达式和来源相关性可用性，并为动态选择增加 Rust 时序、实际分配和存活内存测量。历史性能差距继续保留，整体运行性能、内存与快于 GC 对照的目标仍未验收。
