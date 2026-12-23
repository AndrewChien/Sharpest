# 字段移出与部分释放：Rust 主对照

日期：2026-12-24。状态：代码生成、布局与单进程 smoke，完整性能/内存验收未完成。

## 相同工作负载

`benchmarks/owned-objects` 新增 partial_owned：每轮构造内嵌 InlinePair，移出 Left，继续访问剩余 Right 与 Tag，以两个 Leaf 的共享引用做深度 5 的二叉递归；循环结束先清理提取的 Left，再清理聚合剩余的 Right。Rust 使用同形 `#[repr(C)] InlinePair`、两个 `Box<Leaf>` 与部分移动。Sharpest 采用 C# 字段语法和静态移动规则。

双方 Windows x64、x86-64、O2、不额外启用 LTO/PGO，均允许消除不必要分配，没有单边 black_box 或强制内联/分配。Sharpest 为 LLVM 20.1.2，Rust 1.98.1 为 LLVM 22.1.8；优化管线、目标特性、成本模型及运行库差异仍披露。

原始结果：`benchmarks/results/2026-12-24-partial-owned-fields-win-x64/summary.json`。实际计时 DLL、输入/优化 IR、实际 DLL 反汇编、PE 元数据与布局在 `artifacts/owned-objects/2026-12-24-partial-owned-fields-win-x64`。结果目录保存源码快照和 54 项 SHA-256。Python 标准库核验器独立重算保存的计时输出、统计，并核对全部指纹、受测/被反汇编 DLL、分配点、布局及 PE 范围；核验器快照 SHA-256 与报告一致。

```powershell
py eng/verify-recursive-owned-fields.py --kernel PartialOwned `
  benchmarks/results/2026-12-24-partial-owned-fields-win-x64
```

## 正式代码生成与资源

| 对照项 | Sharpest | Rust |
| --- | --- | --- |
| InlinePair 大小 / 对齐 / 偏移 | 24 B / 8 B / 0、8、16 | 24 B / 8 B / 0、8、16 |
| Leaf payload 大小 / 对齐 | 4 B / 4 B | 4 B / 4 B |
| 正常每轮保留的分配点 | 4、4 B | 4、4 B |
| 优化后聚合 alloca | 无 | 无 |
| partial_owned RVA 范围（右端不含） | 1540–15DE | 15C0–16AF |
| 本函数范围字节数 | 158 B | 239 B |
| 入口显式栈保留 / 保存寄存器 | 40 B / 6 个 | 48 B / 7 个 |

正式循环直接保留两个叶对象指针，调用共享引用递归入口后依次释放，没有聚合堆分配、剩余聚合复制或运行时部分状态槽。表中分配由优化后 IR 调用点与实际反汇编共同核对；没有从源码 new/Box 数推断。两方递归热点实际地址均为 180001070，Sharpest 对应 s0，Rust 对应 visit_split；地址相同只是链接布局巧合，不表示机器码相同。

Rust 在本函数中保留分配失败分支、allocator shim 和 size/align 参数；Sharpest 的失败检查由独立 allocator helper 承担。helper 和运行库分摊不同，因此单函数字节数、栈保留与寄存器数不证明整体体积/内存或速度获胜。

四轮 seed=7 的独立 oracle 为 52385。HIR/native 未优化/O2 观察版均为八次分配与释放、累计 payload 32 B、峰值二对象/8 B，最后归零。观察版移除可消除 allocator 契约并插入回调，属于正确性验证。payload 未计 allocator 元数据、碎片、栈、宿主、映像和运行库，没有本负载独立进程内存结论。

字段移出使 class 的直接拥有字段也可能为空，因此本轮撤销 drop helper 的全局子字段 nonnull 承诺。动态路径仍需条件清理；本次具体负载的静态部分状态已被优化消除。原有 nested 正式函数仍为 263 B、每轮四次分配，inline_owned 仍为 234 B、每轮三次分配；三项各有独立核验 JSON。

## 全部同批结果

| 负载 | Sharpest 中位 ms | Rust 中位 ms | Sharpest/Rust |
| --- | --- | --- | --- |
| owned | 0.1119 | 0.1753 | 0.6383343 |
| borrowed | 15.2857 | 13.8644 | 1.1025144 |
| nested | 25.9185 | 26.6542 | 0.9723983 |
| inline_owned | 22.2729 | 22.4042 | 0.9941395 |
| partial_owned | 20.7380 | 20.5527 | 1.0090158 |

每项由 Probe 校验 70 个边界输出与 30 个计时输出，共五项 500 个输出。计时为同一 PowerShell 进程随机交错 15 对，每次 100,000 轮，包含原生委托边界；不含构建、加载或 oracle。Python 分别重放 partial_owned、inline_owned、nested 保存的 30 个计时输出，不能声称独立重算全部 500 个。

borrowed 本轮较差的 1.1025 如实保留。与前一拥有 struct 批次相比，对其优化后递归 IR 函数体仅规范化函数编号后比较，内容相同；这不等于实际二进制、代码布局或耗时完全相同，也不能据此把差距归因于噪声。未进行新一轮进程级采样，既有 borrowed 七进程约慢 Rust 6.5%、Copy struct 约慢 6.7% 的证据继续保留；新 smoke 也不能静默移出记录。

本轮无跨进程区间、正式速度结论或完整内存验收，不并入其他套件几何均值。`eng/measure-owned-objects.ps1` 的既定统计家族仍只含 Owned/Borrowed；其余三项尚无预先固定的进程级协议。

语义验证见 RFC 0008：完整 `eng/verify.ps1` 为 1,313 项通过、0 失败/跳过，七个原生示例运行成功。下一步继续借用来源/返回、字段赋值可用性，以及真实对象寿命和独立内存测量；独立健全性评审与整个语言目标保持未完成。
