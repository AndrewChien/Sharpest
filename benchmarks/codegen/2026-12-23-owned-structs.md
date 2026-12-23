# 拥有型 struct 与 Rust 内嵌拥有值直接对照

日期：2026-12-23。状态：代码生成、布局与单进程计时 smoke；完整性能/内存验收未完成。

## 被测程序和证据

`benchmarks/owned-objects` 的 `inline_owned` 每轮建立 InlinePair，字段为 Left、Right 两个唯一拥有 Leaf 和 Tag；替换 Left 后，以深度 5 的只读二叉递归计算校验和。Sharpest 使用内嵌拥有 struct；Rust 使用同形的 `#[repr(C)] InlinePair`、两个 `Box<Leaf>` 和 `&InlinePair`。这里直接比较 Rust；.NET JIT/NativeAOT 没有参与本轮代码生成判定。

两方均采用 Windows x64、x86-64、O2、不额外启用 LTO/PGO，均允许消除不必要分配，没有单边 black_box 或强制内联/分配。Sharpest 为 LLVM 20.1.2，Rust 1.98.1 为 LLVM 22.1.8；优化管线、目标特性、成本模型及运行库不同，相同 O2 名称不意味着全部配置等价。

原始结果：`benchmarks/results/2026-12-23-owned-structs-win-x64/summary.json`。实际参与计时的 DLL、同次输入/优化 IR、实际 DLL 反汇编、PE 元数据与布局在 `artifacts/owned-objects/2026-12-23-owned-structs-win-x64`。结果目录保存编译器/工作负载源码及 54 项 SHA-256。`inline-owned-evidence-verification.json` 由 Python 标准库独立核对全部指纹、实际被反汇编 DLL、30 个保存的计时输出、统计、布局、保留分配点与 PE 函数范围；同目录的核验器快照 SHA-256 与报告一致。

```powershell
pwsh -NoProfile -File eng/owned-objects.ps1

# 只读复核；--save 仅为新批次生成新报告，不能覆盖既有报告
py eng/verify-recursive-owned-fields.py --kernel InlineOwned `
  benchmarks/results/2026-12-23-owned-structs-win-x64
```

## 内嵌表示和实际分配

| 项目 | Sharpest | Rust |
| --- | --- | --- |
| InlinePair 大小 / 对齐 | 24 B / 8 B | 24 B / 8 B |
| Left / Right / Tag 偏移 | 0 / 8 / 16 | 0 / 8 / 16 |
| Leaf payload 大小 / 对齐 | 4 B / 4 B | 4 B / 4 B |
| 正式优化 IR 每轮保留的分配 | 4、4、4 B | 4、4、4 B |
| 聚合存储 | 一个 24 B 栈聚合，无聚合堆对象 | 一个 24 B 栈聚合，无聚合堆对象 |

上述分配来自正式优化 IR 的实际调用点，并与正式 DLL 的循环反汇编核对；没有从源码 new/Box 次数推断。两方都在新左对象构造完成后释放旧左对象，递归计算期间保留两个 Leaf，循环结束释放它们。聚合中的拥有指针直接在偏移 0/8 处读出，随后访问 Leaf payload，Tag 在 +16；借用直接传聚合地址，没有额外句柄位置。

四轮 seed=7 的独立 oracle 为 53985。HIR 和 native 未优化/O2 观察版均为 12 次分配与释放、累计 payload 48 B、峰值三对象/12 B，最终归零。观察版移除可消除 allocator 契约并插入回调，属于正确性验证；正式计时产物另按上表检查保留分配。payload 不包括 allocator 元数据、碎片、栈、映像、运行库或宿主，尚无本负载独立进程内存结论。

## 实际机器码与未消除差异

实际导出函数范围来自受测 DLL 的 PE 导出及异常函数表：

| 项目 | Sharpest | Rust |
| --- | --- | --- |
| inline_owned RVA 范围（右端不含） | 13D0–14BA | 11B0–1319 |
| 本函数范围字节数 | 234 B | 361 B |
| 入口显式栈保留 | 56 B | 72 B |
| 被调用者保存寄存器 | 8 个 | 8 个 |

两方均保留三次 allocator 调用、三次匹配的释放和一次递归入口调用。Sharpest 将分配失败检查放在独立 allocator helper，Rust 在此函数中保留分配失败分支、allocator shim 和 size/align 参数；helper 与运行库分摊不同，所以函数字节数、显式栈大小不构成整体体积/内存或速度获胜证明。

Sharpest 递归热点为 `s0`，实际地址 180001070；Rust 复用 `visit_pair`，实际地址 180001000。双方都保留两次递归调用、四个被调用者保存寄存器和 40 B 显式栈空间，字段访问及算术宽度对应；寄存器分配和指令选择仍不同。Rust 合并了 class Pair 与 InlinePair 的同形只读递归函数；Sharpest 当前仍保留 `s0` 和 `s2` 两份热点。这是一个仍可研究的重复代码问题，本轮没有把两方机器码宣称为完全一致，也未据此推导耗时归因。

## 计时范围与验收状态

| 负载 | Sharpest 中位 ms | Rust 中位 ms | Sharpest/Rust |
| --- | --- | --- | --- |
| inline_owned | 21.6275 | 23.4283 | 0.9231357 |

同一 PowerShell 进程内随机交错 15 对，每次调用 100,000 轮，计时包含原生委托边界，不包含构建、加载或 oracle。Probe 另验证 70 个边界输出，加 30 个计时输出共 100 个；只有计时输出保存供 Python 独立重放，不能声称 Python 重算全部 100 个。

这次 smoke 没有独立进程重复和置信区间，不能宣称统计显著快于 Rust 或整体达标。本轮同批还运行 owned、borrowed、nested，每项 100 个输出正确；它们不替代原有多进程证据。尤其原 borrowed 七进程约慢 Rust 6.5%、Copy struct 约慢 6.7% 的差距继续保留。当前 `eng/measure-owned-objects.ps1` 的既定统计家族仍仅包含 Owned/Borrowed；InlineOwned/Nested 需要另行固定进程级协议，不与其他套件的几何均值混算。

语言验证见 RFC 0007：完整 `eng/verify.ps1` 为 1,132 项通过、0 失败/跳过，六个原生示例运行成功。下一步继续字段移出/部分初始化和借用来源/返回，并扩展真实分配寿命、allocator 开销与进程内存实验；总目标保持进行中。
