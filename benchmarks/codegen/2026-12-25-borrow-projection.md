# 固定字段恢复与逐字段重建：Rust 主对照

日期：2026-12-25。父提交：`8d67e01`。Rust 继续作为运行性能、内存和代码生成的主对照。证据目录：`benchmarks/results/2026-12-25-borrow-projection-win-x64/`。

## 本轮行为

上一轮只允许同一动态引用的精确候选根完整移出/写回。本轮扩展到该引用下的固定字段子树：

```csharp
ref Pair selected = ref Pick(ref a, ref b, choose);
Node old = selected.Left;
selected.Left = Make(11);
// 两个候选的 Left 均恢复；Right 保持各自原状态。
```

也允许将已移出的拥有 struct 按字段重建：

```csharp
Pair old = selected;
selected.Left = Make(11);
selected.Right = Make(13);
// 所有必需字段均恢复后，才能整体读取或传递 selected。
```

只恢复 Left 时，可读取已恢复的 Left，Right 和整体仍不可读；原值继续由 old 拥有并独立清理。嵌套 struct 的 Copy 标量也必须恢复。类句柄移动后不能直接重建其字段，所有严格类祖先仍须有效；借用冲突、赋值 RHS 的地址保留、只读和元素来源限制继续生效。

## 编译期证明

生产改动只将 OwnershipChecker.CanRepair 的“精确候选根”匹配扩展为“候选根包含当前固定路径”。仍要求同一个稳定独占 loan、全部候选两两不重叠，以及相关叶在移出前确定初始化。每个叶属于至多一个候选子树，不会因为共享同一个父拥有者而混淆选择。

恢复事实仍为 `(loan, owner, leaf)`。写入只恢复其覆盖范围内、具有该 loan 证明的叶；写入父子树可以覆盖已移动的后代，兄弟写入不能恢复被移动的另一字段。CFG 汇合取交集，中间写入先消耗相应事实，loan 结束或循环重新选择会清除旧事实。未移出的叶保持原状态；没有证明的叶继续保守合并。

类祖先的有效性在字段存储前检查。不能先通过已移动句柄写字段，再靠后续完整恢复掩盖非法访问。赋值 RHS 若试图替换任一候选的类祖先，仍报告 OWN2002。不同子别名、out 调用、等价但重新执行的选择调用、部分路径移出及重叠候选的相关性证明没有在本轮开放。

没有修改 SourceOwnership、LIR、LLVM 或 HIR 执行器，没有增加运行时恢复标志、借用表或引用计数。

## 语义与资源验证

20 个新共享程序分别进入实际 C# 行为、独立 HIR 资源和 native O0/O2，共 80 个执行实例。覆盖 class/struct 字段的两个选择方向、整体 struct 移出后部分/完整恢复、多个字段逆序恢复、嵌套 struct 与 Copy 字段、深层类字段、分支、循环重新选择、重复恢复、同一拥有者的不相交候选、数组/List 字段、移回原值、ref 参数恢复、修复后返回引用、兄弟和父子树写入。

全部 20 个案例提供手写分配字节、身份和释放顺序，另经通用缓冲区观察器的 O0/O2、正常/强制搬迁四种组合验证。观察器保留分配副作用，核对清理正确性，不用于推断优化后实际分配或进程内存。

27 项专门测试包括最小复现、17 条源码负例、8 项直接所有权 IR/CFG 检查及一项 RHS 替换候选类祖先负例。直接检查覆盖部分字段可读/整体不可读、后代移动后由父/同路径写回、CFG 交集和不同子 loan 写入不能复用父证明。旧恢复测试移除一条如今合法的部分 struct 恢复负例，并把旧非法类字段写入的断言定位到当场的祖先无效诊断。

最小复现先失败。首批共享筛选的五项失败来自旧拒绝预期、诊断位置和测试在 ref 仍活跃时读取来源；后续筛选的一项失败来自直接 IR 夹具同样绕过活跃引用读取来源。将夹具改为通过原引用访问后，131 项筛选全部通过，包含全部四种观察组合。补充 RHS 祖先替换负例后，最终 27 项专门测试通过。所有初始和修复后日志/TRX 保留。

最终完整串行 Release 门禁通过锁定还原、零警告/错误构建、6,334 项测试（零失败、零跳过）和 26 个原生示例。独立解析 TRX，逐项确认 20 个共享程序的 80 条四路记录、27 项专门测试及四种资源观察组合。门禁前冻结的 167 项源码/配置/资源与四个实际程序集共 171 项指纹均匹配当前工作区；30 项主对照编译器/配置输入一致。日志、TRX、输入快照和逐项计数见本批 `verification/final/` 和 `verification/result.json`。

## Rust 生成代码

新 fields/rebuild 内核采用等价 Rust Box/内嵌 Pair，使用安全的 `mem::replace` 进行字段/整体转移。固定 Windows x64、x86-64，Sharpest LLVM 20.1.2、Rust 1.98.1 / LLVM 22.1.8，O0/O2、无 LTO/PGO。七档 count（-1/0/1/2/31/257/4096）和五档 seed（int.MinValue/-17/0/7/int.MaxValue）共 280 输出和 72 项指纹通过独立复核。双方实际 DLL、Sharpest 前后 IR、Rust IR/汇编和双方实际反汇编全部保存。Rust linker stdout warning 原样保留。

| 优化后内核 | Sharpest | Rust |
| --- | --- | --- |
| fields：alloca / load / store | 0 / 3 / 3 | 0 / 3 / 3 |
| fields：保留分配路径 | 初始 2 次，每轮 1 次 | 初始 2 次，每轮 1 次 |
| rebuild：alloca / load / store | 0 / 6 / 6 | 0 / 6 / 6 |
| rebuild：保留分配路径 | 初始 4 次，每轮 2 次 | 初始 4 次，每轮 2 次 |

fields 的两个常量 Right 节点在两侧均消除，不能按源码分配计数报告实际路径。rebuild 保留两个变化字段的真实访存和分配/释放路径。Sharpest rebuild 的优化后 IR 仍有选择后的空分支及含 null 的句柄 phi，Rust 的控制流和寄存器处理不同；这些差异需后续计时诊断，不把相同 alloca/load/store 数当作性能相同的证明。

发布 DLL 整个 `.text` 为 Sharpest 632 B、Rust 81,880 B，Rust 包含 CRT/allocator；不将段大小当作热点、部署闭包、速度或内存结论。新程序扩大了可编译范围，无法与旧编译器比较其运行时间，因为旧版本在所有权检查阶段拒绝这些源码。

最终编译器另重建上一轮 restore 的 O0/O2 批次（140 输出）和旧 scalar/fields/owned（210 输出）。六个映像对比中，各实现自己的 `.text` 和导出 RVA 与父轮相同。普通 Python 和 `-O` 各拒绝 16 类损坏证据，包括伪造输出、缺失/重复输入、工具链/范围错误、反汇编缺失、映像/指纹不匹配和损坏 PE。

本轮无新增计时、原产物实际堆事件或进程内存测量。整体 Rust 性能/内存、构建时间和快于有 GC 对照的完整目标保持未验收。

```powershell
py -X utf8 eng/verify-borrow-projection.py benchmarks/results/2026-12-25-borrow-projection-win-x64/primary
py -X utf8 eng/check-borrow-projection.py benchmarks/results/2026-12-25-borrow-projection-win-x64/primary
py -X utf8 -O eng/check-borrow-projection.py benchmarks/results/2026-12-25-borrow-projection-win-x64/primary
```
