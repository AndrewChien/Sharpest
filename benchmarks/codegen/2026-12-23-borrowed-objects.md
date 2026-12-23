# 2026-12-23：函数借用直接对齐 Rust

Rust 始终是运行性能、内存和机器码的主对照。这次同时实现 in/ref 函数契约，并以 Rust 的 Box<Node>、&mut Node 和 &Node 检查借用调用产生的实际成本。.NET 的反汇编没有参与本阶段的优化决策。

## 等价负载和证据

benchmarks/owned-objects/Kernels.cs 的 borrowed 导出每轮构造 Node，经 ref 修改字段，再以深度 5 的二叉递归 in 借用读取同一对象，更新 checksum，轮末释放。Rust main.rs 使用相同字段布局、算术回绕、递归和输入。in class 在 Sharpest 冻结句柄及负载；Rust 的 &Node 直接只读借用负载，二者无需相同的源码级指针表示。没有单边 black_box、强制分配、强制内联或 LTO/PGO。

独立 oracle 把递归展开成模 65536 的线性递推系数，不复制被测递归实现。每项校验 70 个边界输出和 30 个计时输出；保留原先 owned 负载及其独立 oracle。每个批次保存源码快照、SHA-256、实际 DLL、同次 Rust 构建的 IR/汇编、Sharpest 优化后 IR、实际 DLL 反汇编与布局。

配置仍为 Windows x64、x86-64、O2：Sharpest LLVM 20.1.2/default<O2>/codegen Default（2），Rust 1.98.1/LLVM 22.1.8/opt-level=2/panic=abort。名义 O2 相同不代表版本、目标特性和成本模型相同。

## 三个保留批次

结果目录位于 benchmarks/results，产物位于 artifacts/owned-objects 下的同名目录。三个批次均保留，未覆盖：

| 批次后缀 | borrowed Sharpest ms | borrowed Rust ms | Sharpest/Rust | 已确认的代码生成差异 |
| --- | --- | --- | --- | --- |
| borrowed-objects-initial-win-x64 | 14.9822 | 13.9363 | 1.0750 | 句柄位置二次解引用、一次多余的空句柄 drop、更多字段存取 |
| borrowed-objects-contract-win-x64 | 14.5645 | 13.7140 | 1.0620 | 准确的借用参数属性消除空 drop 和部分冗余访存；句柄位置仍存在 |
| borrowed-objects-payload-win-x64 | 15.2720 | 14.7723 | 1.0338 | in class 内部直接传 payload，句柄 alloca 和二次解引用消除 |

所有目录名均以前缀 2026-12-23- 开头。计时是一个宿主进程内随机交错的 15 对样本、每次 100,000 轮；含 native 委托边界，排除加载、预热、oracle 和构建。没有跨进程区间。批间绝对耗时也发生了变化，不能从这些比率推断统计显著的改进幅度。采用代码改动的依据是可证明的借用契约、已观察到的冗余消除和回归结果；当前仍记录相对 Rust 的耗时差距。

新批 owned 中位数为 Sharpest 0.1119 ms、Rust 0.1746 ms，比值 0.6409；双方继续消除 owned 的堆分配。它与 borrowed 的真实保留分配情况分开报告。

## 同一产物的 7 进程采样

在上述 payload 批次之后，对同一源码快照和同一对 DLL 做 7 个独立宿主进程采样，不重新编译。采样前后核对原有全部指纹，原始 smoke summary 不变。执行前将固定协议保存为 process-sampling/protocol.json：每项/实现/进程 15 样本、每次 100,000 轮、逐进程计算成对比值均值，再对 7 个进程做 10,000 次 bootstrap。两个对象比较采用 Bonferroni 家族 alpha=0.05，单侧分位 97.5%，不与整数/结构体套件混算。

| 案例 | Sharpest 中位 ms | Rust 中位 ms | 中位比 | 成对均值比 | 校正单侧上界 |
| --- | --- | --- | --- | --- | --- |
| owned | 0.1118 | 0.1748 | 0.6396 | 0.6381 | 0.6434 |
| borrowed | 14.7875 | 13.8837 | 1.0651 | 1.0635 | 1.0879 |

两个案例共 1,400 个功能/计时输出全部校验。独立 Node 脚本 verify-analysis.mjs 核对 11 项指纹、210 对计时输入/输出和全部中位数/成对均值；独立枚举 7^7=823,543 个重采样组合，得到精确 bootstrap 上界 0.6436/1.0880，与 Monte Carlo 上界接近。脚本、逐进程原始数据、analysis.json 与 analysis-verification.json 均保留在 payload 结果目录的 process-sampling 子目录。

**当前 borrowed 差距按多进程中位比约 6.5% 报告。** 单进程 3.4% 只是先前 smoke，不能挑选较好数字作为主结论。7 进程的 percentile bootstrap 仍有有限样本覆盖率限制；本轮没有对三个编译器候选分别进行进程级配对 A/B，因此也不提供候选间优化收益区间。完整内存和语言验收仍未完成。

## 实际 Rust 热点对齐

最初 Sharpest 的 Visit(in Node) 传 ptr-to-handle。基础分支先 load ptr 再 load i32；递归返回后读取 Point.X 也先 load ptr。Rust visit(&Node) 直接使用 payload 指针。Sharpest 的 ref Node 允许替换调用者对象，必须保留句柄位置；in Node 冻结位置及负载，具备直接传 payload 的条件。优化只改变这一内部表示，没有削弱 ref 替换语义。

当前发布 IR 的递归基础分支直接 load i32, ptr %a0，递归分支直接以 %a0 调用自身并读取偏移 8。memory(argmem: read) 由优化器自行推导。调用者不再保留 alloca ptr、句柄 lifetime 或多余空 drop，每轮仍有一对真实 allocator/drop 调用。

实际 DLL 的对应读取为：

```asm
; Sharpest：递归返回读取 Point.X；基础分支读取 Value
add esi,dword ptr [rdi+8]
add esi,dword ptr [rcx]

; Rust：相同字段的直接读取
add r8d,dword ptr [rsi+8]
add r8d,dword ptr [rcx]
```

payload 批次 Sharpest 递归函数在 RVA 0x1070–0x10BE（79 字节），Rust 在 0x1000–0x1057（88 字节）。两者均保存 4 个非易失寄存器、预留 40 字节调用空间，执行两次递归调用并组合返回值；寄存器分配和部分调度仍不同。不是逐字节相同，也不把更小的函数直接当作更快的证明。Sharpest borrowed 导出 RVA 为 0x1160，Rust 为 0x1060；DLL 元数据与反汇编可据此复核热点。

双方 borrowed 循环都保留 16 字节 payload 的分配和释放，布局仍为句柄 8/8、payload 16/4、字段偏移 0/4/8。Sharpest 目前经零初始化的 Windows HeapAlloc 和 noinline wrapper，Rust 使用默认 allocator 及其 shim；实际分配/零初始化、wrapper 与寄存器差异尚未逐项隔离，不能把当前多进程约 6.5% 差距全归因于某条指令或分配器。

## 资源证据与剩余门槛

完整回归同时覆盖 34 个新借用程序和 36 个原有拥有程序。HIR 资源执行器与原生观察回调独立比较；实际 borrowed 基准小输入 4 轮、seed=7 的期望输出为 16039，每轮一个逻辑对象，观察产物逐个核对分配/释放、指针身份和无遗漏资源。观察产物有可见回调并移除可消除的 allocator 契约，不能冒充正式产物的内存测量。

完整 eng/verify.ps1 为 832 项测试通过、0 失败、0 跳过，4 个原生示例成功。payload 结果目录的 verify-evidence.ps1 核对 54 项原始指纹、21 项验证快照、两个内核各 15 对初始计时输出、布局和保存的 TRX；原有整数/结构体 DLL 的整个 .text 仍与此前基线的 512 字节一致。首次新增基准资源观察曾因未限定命名空间的测试类型标签失败；已修复观察器，保留失败 TRX，正式原生执行结果不受该标签问题影响。

反汇编确认正式产物每轮保留分配，仍不等同于已测到 native allocator 元数据、堆高水位、独立进程 RSS 或完整部署依赖。下一阶段继续独立内存报告、长命对象与集合。只有完整代表套件、Rust 主指标和内存证据通过后才能宣称完成目标；.NET 的补充胜出不能覆盖这些缺口。
