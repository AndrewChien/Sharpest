# 条件 ref 表达式：语义与 Rust 代码生成对照

日期：2026-12-25。父提交：`656b6fd`。Rust 是运行性能、内存和生成代码的主要对照。证据目录：`benchmarks/results/2026-12-25-conditional-ref-win-x64/`。

## 本轮行为

Sharpest `.sp` 源码现在支持 C# 的条件引用拼写：

```csharp
static ref int Choose(ref int a,ref int b,bool choose)
    => ref(choose?ref a:ref b);

int a=1;
int b=7;
ref int selected=ref(false?ref a:ref b);
selected++; // 修改 b
```

条件只计算一次，只有被选分支执行调用、下标计算和临时值构造。结果可用于引用局部初始化、按值读取、赋值/复合赋值/增减、in/ref/out 实参及引用返回。两个分支必须是类型完全相同的已有位置，不进行 byte/int 提升。任一分支只读时，整个结果只读，不能通过直接读取移出拥有值。

HIR 独立执行器返回实际选中位置。LIR 在各分支计算地址，LLVM 在汇合处使用 `phi ptr`，不增加运行时引用栈槽。分支求值可能产生边界检查的内部 LLVM 基本块，因此另设只发射地址的出口块，确保 phi 的前驱确实存在。分支局部调用 loan 在汇合处转换为外部父借用路径；候选、父链和元素来源均保留。

静态检查继续保留全部候选，即使条件是常量。多来源移出可能使任一候选失效，一次写入不能把全部候选认定为恢复。混合普通根、拥有字段或数组元素的赋值会保留所有相关地址依赖，复合赋值和拥有值移动使用实际地址。ref/out 调用使所有可能写入根的数值事实失效。依赖来源相关性才能证明安全的程序仍可能被保守拒绝。

来源推断允许先从一侧建立递归锚点，再在不动点完成后逐一验证两个分支。合法输入分支不能掩盖另一侧的局部、临时值或无来源分支，包括经过局部别名和转发调用的情况。

## 语义与资源验证

40 个新增共享程序分别进入 C# 行为、独立 HIR 资源及 native O0/O2 四条路径，共 160 个测试实例。覆盖选择两侧、条件/调用只求值一次、未选越界分支、嵌套、父借用、字段、只读根句柄与字段返回 ABI、递归、数组/Span 元素、数组/List 句柄、拥有值移动/替换、两阶段实参、ref/out 以及有符号余数。

全部 40 个案例另接入现有通用缓冲区观察器：18 个分配案例使用手写字节数、身份和释放顺序，其余 22 个要求空轨迹，在 O0/O2 与正常/强制搬迁分配器的四种组合检查。观察插桩保留分配副作用，只验资源语义，不用于推断未插桩程序的分配消除或内存表现。

26 项专门测试包含全部候选权限、两种只读分支顺序、局部/临时逃逸、不同类型或非位置分支、未初始化、动态移动后的错误恢复，以及拥有元素通过条件引用和后续调用转发仍不得移出。专项 622 项全部通过；初始 247 项通过记录亦保留。专项之后将分支 loan 收集限制在本条件新增的块内，避免每个条件扫描整个既有函数；最终实现由完整门禁和重新构建的 Rust 主对照验证。该调整未单独测量编译耗时。

最终串行 Release 门禁通过锁定还原、构建（零警告/错误）、6,128 项测试（零失败、零跳过）和 26 个原生示例。独立解析 TRX 并核对 40 个新案例的 160 项执行记录、26 项专门测试和四种通用资源观察组合；140 项源码/配置/程序集指纹及 37 项主对照源码快照匹配。日志、TRX、冻结输入和计数见本批 `verification/result.json`。

## Rust 主对照

冻结目录：`primary-conditional-ref/`。沿用已有 scalar/fields/owned 三个导出及独立 oracle，只将 Sharpest 的三个选择 helper 从分支 `return ref` 改为条件 `ref`。Rust 原有 `if choose { a } else { b }` 已表达相同选择，源码保持原字节。双方使用相同 C ABI `(int rounds,int seed) -> int`，每轮按索引奇偶选择标量、结构体字段或拥有对象句柄并执行递推。

Windows x64、x86-64、O2、无 LTO/PGO。Sharpest LLVM 20.1.2；Rust 1.98.1/LLVM 22.1.8，同名 O2 不代表相同优化管线。两个实现、三个导出、七种 rounds 和五种 seed 共 210 个输出通过 Python 任意精度独立 oracle；55 项源码、产物和输出指纹核对通过。实际 DLL、双方反汇编、优化前后 LLVM 及 Rust 汇编均归档。

| 优化后导出 IR | Sharpest alloca/load/store | Rust alloca/load/store | 调用观察 |
| --- | --- | --- | --- |
| scalar | 0/0/0 | 0/0/0 | Sharpest 无调用；Rust 有 llvm.assume |
| fields | 0/0/0 | 0/0/0 | Sharpest 无调用；Rust 有 llvm.assume |
| owned | 0/5/5 | 0/5/5 | 双方保留两次分配及两次释放路径；Rust 另有 shim/失败路径 |

Sharpest 优化前模块包含三个真实条件指针 phi。与父提交冻结的 `primary-multi-source-calls-verified-ir/` 比较，两种实现各自整个 `.text` 虚拟字节及导出 RVA 完全相同：

| 实现 | .text 虚拟字节 | SHA-256 |
| --- | --- | --- |
| Sharpest | 590 | DBDFC1ED71652682079ACC0C8B043DB52F4023F424D753BC94619F13FE3DE6B1 |
| Rust | 81,608 | D4993A67E84517B160611FE81ADDBA7EFE53DA7D4B3515777271B8C445FF9FB2 |

逐字节比较见 `verification/conditional-ref-comparison.json`。这里确认的是各实现相对上一轮自身产物不变，不是声称两种语言生成相同代码。IR 指令数也只是静态计数。Rust `.text` 含 CRT/helper，不能把整个段大小当作应用部署体积或进程内存。

## 复核与剩余范围

```powershell
py -X utf8 eng/verify-multi-source-borrows.py benchmarks/results/2026-12-25-conditional-ref-win-x64/primary-conditional-ref
./eng/verify.ps1 -Configuration Release
```

重新生成证据须给 `eng/multi-source-borrow-codegen.ps1 -OutputDirectory <全新目录>` 一个唯一目录，再用同一验证器检查，可对新目录添加 `--save`。历史目录不覆盖。

ref Span 句柄条件合并、普通条件表达式返回 Span、ref 重新绑定、来源相关性恢复、跨包契约及完整健全性评审仍待完成。本轮没有新增运行时计时、进程内存或完整构建成本测量；三个内核未增加机器码成本，不构成 Rust 级总体性能、内存或快于 GC 实现的验收。
