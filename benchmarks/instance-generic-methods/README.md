# 实例泛型方法的 Rust 主对照

Sharpest 接收者泛型与 Rust `impl` 泛型实现相同任务：只读选择 int／byte／16位码元、可写接收者 ref 交换、拥有对象选择，以及泛型拥有者 `Slot<T>.Replace<U>` 替换拥有缓冲区。普通非泛型缓冲区替换作为额外控制。双方保留 NoInlining／inline(never)，统一 C ABI，保存实际对象、LLVM IR、DLL 反汇编和实例报告。

```powershell
pwsh -NoProfile -File eng/check-instance-generic-methods.ps1 -OutputDirectory artifacts/instance-generic-methods-new
py -X utf8 benchmarks/instance-generic-methods/verify.py verify artifacts/instance-generic-methods-new
py -O -X utf8 benchmarks/instance-generic-methods/verify.py verify artifacts/instance-generic-methods-new
py -X utf8 benchmarks/instance-generic-methods/codegen.py artifacts/instance-generic-methods-new
```

需要 Windows x64 工具链、PowerShell7、本机 rustc、.NET SDK 和10.0.10运行时。入口在全新目录构建，不覆盖旧证据。Rust 为本机工具链，准确版本随产物保存；opt-level=0／2、单 codegen-unit、panic=abort、target-cpu=x86-64，无 LTO／PGO。Sharpest 固定默认 Dev／Release 后端配置。

输入包含11个 int 边界值的组合、固定种子的2,048个随机三元组、完整65,536个16位码元，以及长度0至65,536的缓冲区和四种种子。每份库检查271,860个实际 int32 返回值，四库合计1,087,440个；宿主逐值写入独立二进制，Python按自己的整数与截断规则重新生成全部预期，完整比较文件，不只比较聚合哈希。

宿主复用既有模块 IAT 观察器。每份库先通过实际导入槽完成17 B分配／释放正校准，再观察128个标量／拥有调用和72个缓冲区调用。标量泛型零请求；拥有对象选择同时保有两个4 B对象；非空双缓冲区累计及峰值请求均为4×length B，空缓冲区零请求，全部释放。Sharpest class 请求零初始化（flags=8），Rust Box<Leaf> 请求 flags=0；两方零初始化数组均 flags=8。保留请求标志差异，不将请求字节相同称为执行指令相同。这里只观察目标模块 HeapAlloc／HeapFree 请求及 HeapSize，不涵盖完整分配器元数据或进程总内存。

复核器还从实际 COFF 符号重算六个泛型实例代码区间，核对实例报告和保留的直接调用。对象区间含尾部对齐；报告用于定位生成代码成本，不能替代运行时间或完整体积测量。本探针不计时，不构成全语言性能／内存／编译速度验收，不将 .NET 宿主作为目标代码速度基线。阶段结果、失败与完整门禁范围见 [专题记录](../../docs/2026-12-27-实例泛型方法.md)。原始二进制、日志与返回值只保存于忽略目录。
