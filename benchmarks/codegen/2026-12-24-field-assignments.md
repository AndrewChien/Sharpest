# 字段赋值地址保留：Rust 主对照

日期：2026-12-24。范围：代码生成、布局、资源正确性与单进程 smoke；完整性能/内存验收未完成。

## 等价任务

`benchmarks/owned-objects` 新增 transfer_owned：每轮构造内嵌 InlinePair，包含两个唯一 Leaf 和 Tag，先借用两片叶对象做深度 5 的二叉递归；直接执行 Left=Right，释放旧 Left 并把 Right 移入；再对保留的同一个 Leaf 传入两次共享借用做第二次递归，最后释放它。Rust 使用同形 repr(C) struct、两个 Box 和相同的部分移动赋值。

双方 Windows x64、x86-64、O2、不额外启用 LTO/PGO，均允许普通内联、分配消除与标量替换，没有单边 black_box 或强制分配。Sharpest 使用 LLVM 20.1.2，Rust 1.98.1 使用 LLVM 22.1.8；版本、管线、目标特性、成本模型及运行库差异仍存在。

原始结果：`benchmarks/results/2026-12-24-field-assignments-win-x64/summary.json`。实际受测 DLL、输入/优化 IR、实际 DLL 反汇编、PE 元数据与布局在同名 `artifacts/owned-objects` 目录。源码/产物的 54 项指纹保留；核验器单独保存快照和 SHA-256。没有覆盖任何旧批次。

```powershell
py eng/verify-recursive-owned-fields.py --kernel TransferOwned benchmarks/results/2026-12-24-field-assignments-win-x64
```

核验器默认只读；--save 仅能创建新报告。它独立重算保存的 30 个计时输出，核对指纹、统计、受测/被反汇编 DLL、分配点、布局及 PE 范围。该批次四项字段负载各有独立核验 JSON。C# Probe 另校验每项 70 个边界输出；这些边界结果没有逐项保存给 Python，不能声称 Python 重算全部 600 个输出。

## 正式代码生成与资源

| 对照项 | Sharpest | Rust |
| --- | --- | --- |
| InlinePair 大小 / 对齐 / 偏移 | 24 B / 8 B / 0、8、16 | 24 B / 8 B / 0、8、16 |
| Leaf payload 大小 / 对齐 | 4 B / 4 B | 4 B / 4 B |
| 每轮保留的分配点 | 4、4 B | 4、4 B |
| 优化后聚合 alloca | 无 | 无 |
| transfer_owned RVA 范围（右端不含） | 15E0–16B3 | 16B0–17D8 |
| 本函数范围字节数 | 211 B | 296 B |

正式优化 IR 和实际 DLL 均表现为：两次分配 → 对两个指针做第一次递归 → 释放旧左指针 → 用右指针同时充当两个只读参数做第二次递归 → 释放右指针。没有聚合复制、动态部分状态槽或 null 清理分支。Sharpest 递归入口为 s1，Rust 为 visit_split；两者都没有保留 alloca。

Rust 内核仍直接包含 allocator shim、size/align 参数及失败分支，Sharpest 把部分逻辑交由独立 allocator/drop helper。函数体大小不等于总运行库体积或运行速度，不能凭表中的字节差额宣称获胜。

四轮 seed=7 的独立 oracle 为 27707；HIR/native O0/O2 观察版均为八次分配与释放、累计 payload 32 B、峰值二对象/8 B，最终归零。旧 Left 在第二次递归前已经释放。观察版为不可消除 allocator 加入事件回调，属于正确性验证，不参与正式计时。payload 不包含 allocator 元数据、碎片、栈、宿主和进程内存。

## 同批全部结果

| 负载 | Sharpest 中位 ms | Rust 中位 ms | Sharpest/Rust |
| --- | --- | --- | --- |
| owned | 0.1118 | 0.1750 | 0.6388571 |
| borrowed | 15.3085 | 14.4523 | 1.0592432 |
| nested | 26.7309 | 27.1241 | 0.9855037 |
| inline_owned | 23.0485 | 22.5987 | 1.0199038 |
| partial_owned | 20.7645 | 20.5741 | 1.0092544 |
| transfer_owned | 34.1010 | 33.3193 | 1.0234609 |

六项各校验 100 个输出，共 600 个。计时为同一 PowerShell 进程中随机交错 15 对，每次 100,000 轮，包含原生委托边界；不含构建、加载或 oracle。新 transfer_owned 比值按本次 smoke 报告为约慢 2.35%，没有跨进程区间或正式统计结论。

之前 Copy struct 约慢 Rust 6.7%、borrowed 递归多进程约慢 6.5%，以及上轮 borrowed 较差 smoke 比值 1.1025 的证据继续保留。本次没有新进程级或独立内存结论；不同批次变化不能直接归因于本次只影响静态检查的地址保留。`eng/measure-owned-objects.ps1` 的既定统计家族仍只有 Owned/Borrowed，其余四项尚未加入固定的进程级协议，不混入原有几何均值。

## 语义回归

完整 `eng/verify.ps1` 构建 0 警告/错误，1,662 项测试通过、0 失败/跳过，九个原生示例全部成功。新增 34 个源码正例进入 C# 输出、HIR 资源、native O0/O2 四条路径；17 个源码负例、4 项手写资源顺序、分配消除、实际基准小输入和 23 项直接 IR/CFG 检查通过。

两个 native 资源观察测试各自核对 232 个共用源码程序和五个实际对象基准小输入的指针身份、释放成功、事件、累计/峰值 payload 与最终归零。完整规则及限制见 RFC 0010，测试不替代外部健全性评审或整个语言验收。
