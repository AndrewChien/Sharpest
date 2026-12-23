# 拥有字段赋值结果与 Rust 主对照

日期：2026-12-24。范围：当前 class/struct 子集、代码生成和正确性；对象套件另有单进程 smoke，完整性能/内存验收未完成。

## 语义与验证

RFC 0011 把根变量赋值结果规则扩展到字段：`Leaf r=box.Child=MakeLeaf(7)` 将刚写入 Child 的值移到 r，Child 随后须恢复；`(box.Child=MakeLeaf(7)).Value` 读取字段，隐式 in 实参借用目标，两者均保持 Child 有效。独立语句与 for 增量表达式丢弃结果，不移出新值。Copy 赋值作为 in 实参继续使用值快照。

42 个新增共用程序覆盖链式/自赋值、class/struct 混合路径、拥有型 struct 结果、按值实参、返回、对象初始化、字段接收者、隐式 in、条件、循环及部分恢复，分别通过实际 C# 输出、独立 HIR 资源、native O0/O2 四条路径。另有 22 项源码/函数契约负例、6 项手写资源顺序、4 项分配消除和 1 项显式展开对象文件对照。

完整 `eng/verify.ps1` 构建 0 警告/错误，1,863 项测试通过、0 失败/跳过，十个原生示例全部成功。两个真实堆观察测试各自运行 274 个共用程序及五个对象基准小输入，核对身份、事件、释放成功、累计/峰值 payload 和最终归零。此验证不替代完整借用健全性评审。

## 直接对齐 Rust 后发现并修复的分配差距

新建 `benchmarks/assignment-expressions/Heap.cs` 与等价 Rust `Box` 程序。Holder 拥有内嵌 Bundle，Bundle 拥有内嵌 Owner 和独立 Leaf；构造后替换 Owner，再把赋值结果移出，返回两个叶值之和。独立 oracle 为按 int32 回绕的 `2*seed+8`。

```powershell
pwsh -NoProfile -File eng/assignment-expression-codegen.ps1
py eng/verify-assignment-expression-codegen.py benchmarks/results/2026-12-24-assignment-expression-heap-scalar-stores-win-x64
```

Sharpest / Sharpest 显式展开 / Rust 均正常优化，允许消除分配，没有单边 black_box、禁止内联或强制分配。固定 Windows x64、x86-64、O2、不额外启用 LTO/PGO；Sharpest LLVM 20.1.2 与 Rust 1.98.1 的 LLVM 22.1.8 不同。Rust 构建保留 MSVC 链接器输出导致的 linker_messages 警告；实际产物及输出核验成功。

| 对照项 | Sharpest 修复前 | Sharpest 修复后 | Rust |
| --- | --- | --- | --- |
| 优化模块中的实际 allocator 分配点 | 40、4、4 B | 无 | 无 |
| 优化模块中的 alloca | 无 | 无 | 无 |
| 热点计算 | 分配、聚合读写、清理及求和 | `2*seed+8` | `2*seed+8`，另有四次空 allocator shim 调用 |
| 与显式“先赋值、再移出”版本的 .text | 相同 | 相同 | 不适用 |

失败批次保存在 `results/2026-12-24-assignment-expression-heap-win-x64`，修复批次为 `results/2026-12-24-assignment-expression-heap-scalar-stores-win-x64`。每批各 117 个输出由运行探针校验，Python 再独立重算保存的全部输出并核对 59 项指纹与实际 .text。两批均保留源码与优化 IR。修复前的三个分配点来自全模块静态调用检查，不称为独立 allocator 运行事件计数。

原因定位在拥有型 struct 的聚合存储：LLVM 20 无法从这些堆内聚合写入中继续消除部分指针分配。后端将 LirStore 中非 Copy struct 的写入按声明顺序递归拆成字段存储，使既有优化器看清指针；Copy struct、布局和转移/清理契约保持原规则。该改变没有依赖示例名称或输入值。

修复后的实际 Sharpest DLL 热点为 `lea eax,[rcx*2+8]` 与 `ret`，整个 .text 为 8 B；Rust 热点仍包含四次空 allocator shim 调用及相同计算。Rust DLL 还含 CRT 等运行库代码，不能按整个 DLL .text 大小宣称部署体积或内存获胜。本轮没有对该小函数进行计时或独立进程内存测量，不能把分配消除外推到任意对象图。

## 原有对象负载继续保留 Rust 差距

transfer_owned 改为 `Leaf retained=current.Left=current.Right`，再借用 retained 做第二次深度 5 递归。Rust 显式字段转移后移动到局部 retained。双方实际优化产物每轮仍两次 4 B 分配、无聚合存储；四轮 seed=7 输出 27707，HIR/native 观察版仍为八次分配/释放、累计 payload 32 B、峰值二对象/8 B。payload 不包含 allocator、栈、宿主和进程内存。

回归结束后单独运行的批次为 `results/2026-12-24-assignment-expressions-post-verification-win-x64`，六项各校验 100 个输出，共 600 个。四项字段负载各独立重算保存的 30 个计时输出并核对 54 项指纹、布局、分配及实际 PE 范围；每项另有 70 个边界输出仅由 C# Probe 校验，未逐项保存给 Python。

| 负载 | Sharpest 中位 ms | Rust 中位 ms | Sharpest/Rust |
| --- | --- | --- | --- |
| owned | 0.1122 | 0.1752 | 0.6404110 |
| borrowed | 14.8767 | 13.8156 | 1.0768045 |
| nested | 25.4476 | 25.9289 | 0.9814377 |
| inline_owned | 21.8010 | 21.9536 | 0.9930490 |
| partial_owned | 20.6163 | 20.4722 | 1.0070388 |
| transfer_owned | 33.6578 | 33.3772 | 1.0084069 |

仍是单进程随机交错 15 对、每次 100,000 轮、包含原生委托边界的 smoke；没有跨进程区间。transfer_owned 按本批约慢 0.84%，borrowed 约慢 7.68%。对象 suite 的 Sharpest 整个 1,715 B .text 与上一轮字段赋值批次逐字节相同，不能把批间耗时变化归因于本轮新语法或标量存储改动。Copy struct 多进程约慢 Rust 6.7%、borrowed 多进程约慢 6.5% 的原有证据继续保留。

本轮初次对象 smoke（`results/2026-12-24-assignment-expressions-win-x64`）与完整回归重叠，`timing-status.json` 已标记其计时不可用于比较；全部原始样本、源码、正确性与反汇编证据继续保留，未覆盖或改写原始 summary。新 post-verification 批次在回归进程结束后运行。既定多进程统计家族仍只有 Owned/Borrowed，没有把四项新增字段负载混入原有几何均值。

## 后续工作

继续借用来源与返回契约、借用局部的活跃区间和逃逸边界；扩展真实寿命、allocator 和独立进程内存实验。Rust 始终是主对照，.NET 比较另行披露；当前结果不足以通过整门语言的性能、内存或安全验收。
