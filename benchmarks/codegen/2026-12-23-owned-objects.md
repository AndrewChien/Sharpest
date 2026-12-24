# 2026-12-23：唯一 class 直接对齐 Rust Box

主对照是 Rust。这个实验从仅含 Copy 字段的唯一 class 出发，同时检查相同 Box 算法，不用 .NET 的反汇编或计时替代 Rust 目标。完整语言的性能、内存和编译速度仍未验收。

## 受测负载与配置

- Sharpest 源码：benchmarks/owned-objects/Kernels.sp；Rust：benchmarks/owned-objects/main.rs。
- 每轮构造含 int、bool、Copy Point 的对象，按值交给 Advance，修改字段并返回拥有权，消费字段后在该轮结束释放；返回 checksum。Rust 使用 Box<Node>，加法/乘法在需要时明确 wrapping，与 Sharpest 的 unchecked 结果一致。
- DLL 导出均为 owned(int rounds, int seed) -> int。不同源码的独立较宽算术 oracle 逐次校验输出。负 rounds 不执行循环。
- Windows x64 / x86-64 / 名义 O2。Sharpest LLVM 20.1.2、default<O2>、目标代码生成 Default（2）；Rust 1.98.1、LLVM 22.1.8、opt-level=2、panic=abort。没有给任一方加 LTO/PGO。Rust IR 自报的额外目标特性与管线成本模型仍可能不同，原始属性完整保留。
- 两方均允许消除不必要分配，没有仅对 Rust 使用 black_box 或其他阻止优化的手段。

源级对象创建不保证一次真实堆分配。消除不逃逸对象本身是主目标的一部分，不能为了让 Sharpest 看起来接近 Rust 而强制后者分配。

## 首轮失败及原因

结果目录：benchmarks/results/2026-12-23-owned-objects-initial-win-x64。实际受测 DLL、IR、反汇编、PE 证据在 artifacts/owned-objects/同名目录；源码快照保存于结果目录 sources。原始结果未覆盖。

100,000 轮的单进程中位数为 Sharpest 3.6178 ms、Rust 0.1712 ms，比值 21.132009345794394。70 个边界输出与 30 个计时输出均正确。

Sharpest 的优化后 IR 已内联业务函数、消除部分中间复制，但循环仍保留 GetProcessHeap、HeapAlloc(16, zeroed)、字段存储和 HeapFree；还需要处理真实分配失败。Rust 的优化后 IR 已完全消除 Box 的真实分配/释放，仅保留算术和每轮一次 no_alloc shim 调用。实际 Rust DLL 的该 shim 只有 ret。

这说明共同语法、相同布局和正确移动/drop 并不自动带来 Rust 级代码生成。首个应解决的差距是给 LLVM 准确表达分配器语义。

## 候选与采用范围

在相同首轮输入 IR 上比较三个候选，未修改 Rust DLL：

| 候选 | 单进程中位比 | 结果与决定 |
| --- | --- | --- |
| 仅 allockind/allocsize/allocptr/family | 约 21.2665 | helper 过早内联，堆调用仍在；未采用这个单独候选 |
| 上述属性 + allocator/drop helper noinline | 约 0.6399 | 业务函数仍可正常内联，LLVM 能识别并消除分配/释放；采用 |
| 再加 allocation helper memory 属性 | 约 0.6392 | 没有必要引入更强的显式内存效果假设；未采用 |

候选探索是单进程观察，不具有区分后两个候选微小差异的统计能力。采用理由是更少的语义假设与已确认的分配消除。探索输入、优化后 IR、样本和运行器保留在 benchmarks/results/2026-12-23-allocation-contract-experiments。

正式 helper 分别声明：noalias 返回、allocsize(0)、allockind("alloc,zeroed")、alloc-family="sharpest_alloc"；释放函数返回 void、参数 allocptr、allockind("free") 且 family 相同。使用 void wrapper，未给实际返回 i32 的 HeapFree 伪造 free 函数签名。noinline 保留分配器边界，普通业务函数继续正常优化。没有人为声明 memory(none)；后端在消除所有堆调用后可以自行推导纯函数属性。

该契约要求逻辑对象构造允许分配消除；实际必要分配失败仍按当前 panic 约定退出 70。以后加入用户构造/析构、可观察分配器或 FFI 时，必须验证这些副作用不会被相同属性省略。细则见 RFC 0004。

## 采用后的实际产物

结果目录：benchmarks/results/2026-12-23-owned-objects-allocator-win-x64。其 summary、源快照和 artifacts/owned-objects/同名目录对应实际构建与实际被计时的 DLL。

| 指标 | Sharpest | Rust |
| --- | --- | --- |
| 句柄大小 / 对齐 | 8 / 8 | Box<Node> 8 / 8 |
| payload 大小 / 对齐 | 16 / 4 | repr(C) Node 16 / 4 |
| Value / Flag / Point 偏移 | 0 / 4 / 8 | 0 / 4 / 8 |
| 优化后实际堆分配/释放调用 | 消除 | 消除 |
| 导出热点函数 | 无调用、无栈帧；主循环展开两轮 | 每轮一次 ret shim 调用，保存 rsi/rdi/rbx 并预留 32 字节调用空间 |
| 导出函数机器码区间 | RVA 0x1000–0x1094（149 字节） | RVA 0x1000–0x1058（89 字节），另有 1 字节 shim |
| 单进程计时中位数 ms | 0.1118 | 0.1748 |
| Sharpest/Rust | 0.6395881006864989 | 基准为 1 |

Sharpest 展开后热点代码反而更大，因此没有以“指令更少”或“函数更小”解释优势。直接 DLL 反汇编确认调用和栈保存差异；计时本身仅支持这个 smoke 的观察，尚未隔离 shim、展开策略、LLVM 版本各自对速度的贡献。

## 验证与限制

656 项测试全部通过。36 个拥有对象程序在 C#、独立 HIR、native dev/release 对照共同结果；15 类源码负例拒绝移动后使用、重复消费、也许移动、循环重复消费、未构造对象字段访问和字段赋值期间的失效地址风险。两个仪器化 native 测试在各自优化级别下运行全部 36 个程序，核对实际 HeapAlloc/HeapFree 指针事件与独立 HIR 轨迹。

仪器化 allocator 有可观察回调，因此测试明确移除可消除的 allockind/family/allocptr 契约；不能用正式优化产物零分配来冒充 drop 正确性。正式产物另外验证运行输出和不逃逸对象消除。生产运行库没有测试计数器。

当前批次 evidence-verification.json 核对 46 项源码快照/产物 SHA-256、15 对计时输入输出、布局及实际被反汇编 DLL 的身份。原来的 integer/structs DLL 另行重新生成，整个 .text 的 512 字节与 storage-lifetime 实测基线完全相同；没有重复计时后再宣称这次拥有对象改动带来原内核的速度提升。

该对象入口每批只有一个进程，15 对随机交错样本；包括两次 native 委托调用边界，排除加载、预热、oracle 和构建。没有跨进程置信上界，不与两项稳态的几何均值合并，也不从两个批间中位数计算优化提升区间。CPU 温度、频率和后台负载没有锁定。

这个案例已变成实际零分配内核，仍缺少真正保留的分配吞吐、长命对象、allocator 元数据、独立进程工作集、共享图和真实模块。相同 payload 布局与零堆调用不能代替这些内存证据，完整 Rust 目标仍在推进。
