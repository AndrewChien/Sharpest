# class 拥有字段：Rust 主对照与递归清理

日期：2026-12-23。状态：代码生成和单进程 smoke，完整性能/内存验收未通过。

## 工作负载与证据

`benchmarks/owned-objects/Kernels.cs` 的 `nested` 导出在每轮构造一个 Pair 和两个 Leaf，替换左侧 Leaf，再对 Pair 做深度 5 的只读二叉递归。Rust 对应 `Box<Pair>`、两个 `Box<Leaf>` 和 `&Pair`，同算法、整数回绕语义、C 布局、输入/输出及 Windows x64/x86-64/O2。双方均允许消除不必要分配，没有为任一侧单独强制分配或内联。

Sharpest 使用 LLVM 20.1.2，Rust 1.98.1 使用 LLVM 22.1.8；相同名义 O2 不代表相同优化管线、目标特性或成本模型。正式产物通过 `eng/inspect-codegen.ps1` 直接反汇编，并保存同次编译的 IR、PE 元数据与布局探针。主要比较对象始终是 Rust，本实验没有使用 .NET 机器码作为达标依据。

原始结果：

- `benchmarks/results/2026-12-23-recursive-owned-fields-win-x64/summary.json`
- `benchmarks/results/2026-12-23-recursive-owned-fields-initialization-win-x64/summary.json`

每个目录保存源码快照和 54 项源码/产物指纹，对应 DLL、输入 IR、优化后 IR、反汇编和布局位于 `artifacts/owned-objects/<同名目录>/`。每项负载由 C# Probe 校验 70 个边界输出和 30 个计时输出；新 `nested` 的每个批次共 100 个输出正确。计时是一个宿主进程中的 15 对随机交错样本，每次调用 100,000 轮，计时不含 oracle/加载/构建，包含 native 委托边界。

Python 标准库独立核验器从递归定义的基向量求系数，重新计算保存的全部 30 个 `nested` 计时输出、两方中位数和比率，并核对全部指纹、实际被反汇编的 DLL、保留分配点、布局及 PE 函数边界。原核验器快照与 `nested-evidence-verification.json` 中的 SHA-256 一致。70 个边界输出只由 C# Probe 校验，没有逐项保存给 Python 重放；不能把独立重算数量写成 100。

```powershell
# 重新验证已有数据，默认只读；--save 仅用于新批次的新报告
py eng/verify-recursive-owned-fields.py `
  benchmarks/results/2026-12-23-recursive-owned-fields-win-x64 `
  benchmarks/results/2026-12-23-recursive-owned-fields-initialization-win-x64
```

## 布局和保留的分配

| 对象 | Sharpest | Rust | 字段偏移 |
| --- | --- | --- | --- |
| Leaf payload | 4 B，对齐 4 B | 4 B，对齐 4 B | Value=0 |
| Pair payload | 24 B，对齐 8 B | 24 B，对齐 8 B | Left=0，Right=8，Tag=16 |
| Pair/Box\<Pair\> 句柄 | 8 B | 8 B | 单指针 |

两批的正式优化 IR 和实际机器码均保留每轮四次分配：Sharpest 请求顺序是 24、4、4、4 B；Rust 是 4、4、24、4 B。Rust 先构造聚合内部的 Box，再构造父 Box；两方的每轮正常路径累计请求同为 36 B，替换计算完成后才释放旧左对象，递归调用期间保留一个 Pair 和两个 Leaf。没有把源码 new 数当成实际分配证明。

小输入四轮、seed=7 的输出为 53985。独立 HIR 和 native 观察版均为 16 次分配/释放、累计 payload 144 B、峰值四个对象/36 B。观察回调核对真实指针、释放成功、序列与字节归零，并移除可消除 allocator 契约。这些数值描述请求 payload；没有测量 allocator 元数据、碎片、栈、宿主、工作集和部署依赖闭包，不能据此通过 Rust 级内存占用验收。

## 从 Rust 对照发现的冗余清理

初版将对象初始值设定项与字段替换降为同一种存储，首次安装 Left、Right 时会先加载其零初值，再条件调用 drop。Rust 的初始化路径没有这两条空值清理路径。

修复后 LirStore 区分 IsInitialization，初次安装不读取/释放原字段。构造检查要求填齐所有没有默认值的拥有字段（SHP3007），当前没有字段移出；ref 临时移出必须在正常返回时恢复。因此递归 drop 的子字段调用可标注 nonnull，根槽位仍允许 null 条件清理。引入部分初始化、析构钩子或失败展开时必须重审此契约。

| 证据 | 首批 Sharpest | 初始化修复后 Sharpest | 同批 Rust |
| --- | --- | --- | --- |
| `nested` 优化 IR 的指针空值比较 | 3 | 1 | 未采用相同空槽清理策略 |
| 实际 `nested` 函数范围 | RVA 1260–138C | RVA 1260–1367 | RVA 11B0–1358 |
| 对应函数字节数 | 300 | 263 | 424 |
| 访存/分配 | 四次分配，包含两条初值空清理路径 | 四次分配，去掉初值空清理 | 四次分配，无初值空清理 |

函数范围从实际 DLL 的 PE 导出及异常函数表读取；这些是单个函数的字节数。Rust 的分配失败路径、shim 和 Sharpest 的独立 allocator/drop helper 分摊不同，所以不能用这张表宣称总程序更小或更快。两批 Rust `.text` 原始节的 SHA-256 完全相同，Sharpest 的整个 `.text` 虚拟大小由 908 B 变成 871 B。

递归热点直接对应 Sharpest `s0`（实际地址 180001070）和 Rust `visit_pair`（180001000）。两方都从 Pair payload 读取 Left/Right 指针，再读取 Leaf 值，Tag 位于 +16；两个递归调用直接传 payload，无句柄位置 alloca。Sharpest 热点保留四个被调用者保存寄存器、40 B 显式栈空间和两次递归调用，Rust 同样如此，但寄存器分配和指令选择不同。这里没有尝试逐字节复制另一版本 LLVM 的结果。

Sharpest 的最终右子字段清理仍保留一次条件分支；本次没有宣称已完全对齐 Rust 代码生成，也没有据计时把差距归因于单条指令。

## 计时及未通过的门槛

| 批次 | Sharpest 中位数 ms | Rust 中位数 ms | Sharpest/Rust |
| --- | --- | --- | --- |
| 首批 | 25.8386 | 26.0430 | 0.992151 |
| 初始化修复 | 25.3841 | 25.5159 | 0.994835 |

两批结果都接近 1。它们没有独立进程重采样区间，且两个实现的绝对耗时同时变化，不能将批间变化归为初始化修复的显著提速。可确认的结果是消除了两条无效清理路径，并缩小了本函数机器码；正式分配数量没有变化。

此结果不并入已有整数/结构体套件的几何均值，也不替代已有 borrowed 多进程约 6.5% 差距。`eng/measure-owned-objects.ps1` 的既定统计家族仍仅包含 Owned/Borrowed，不会自动给 nested 生成跨进程结论。下一步仍需预先固定 nested 的多进程协议、测量实际存活堆与 allocator 开销，并继续拥有型 struct、字段移出、数组/集合和真实迁移模块。
