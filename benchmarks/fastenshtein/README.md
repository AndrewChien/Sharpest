# Fastenshtein UTF-16 迁移验证

主对照为 Rust `u16` 编辑距离实现；C# 执行固定提交的原始上游静态源码，用来验证迁移语义。Rust 的 `char` 不代表 UTF-16 码元，不能直接替代。

先构建 Release 编译器并运行专项测试：

```powershell
dotnet build Sharpest.sln -c Release
dotnet test tests/Sharpest.Compiler.Tests -c Release --no-build --no-restore --filter "FullyQualifiedName~CharTests|FullyQualifiedName~CharExportTests|FullyQualifiedName~FastenshteinTests" --logger "trx;LogFileName=char-module-final.trx" > artifacts/char-module-final.log 2>&1
dotnet restore benchmarks/fastenshtein/host --locked-mode
dotnet restore examples/fastenshtein/host --locked-mode
py -X utf8 eng/fastenshtein.py artifacts/my-fastenshtein-run
py -X utf8 eng/verify-fastenshtein.py artifacts/my-fastenshtein-run --worktree --damage-checks
py -X utf8 -O eng/verify-fastenshtein.py artifacts/my-fastenshtein-run --worktree --damage-checks
```

输出目录必须尚不存在，失败批次也保留。收集器执行全新完整门禁并核对源码/配置/程序集前后指纹；这会运行整个编译器测试套件。

五种配置为原始 C#、Sharpest dev/release 与 Rust opt-level 0/2。每种配置包括全部单码元值与四个固定值的笛卡尔组合、Unicode 边界、确定性随机与长输入；gzip 中逐条保存两份原始 UTF-16 码元及完整距离，独立 Python 二维矩阵 DP 全量复算。另保留只读/不可访问保护页、同址/重叠输入、非法描述符子进程、实际 .NET 文件调用、实际 DLL 的 IR/汇编与旧字节导出的机器码回归。

此入口测正确性、边界和生成代码，尚未测量运行速度、峰值存活堆、进程内存或构建耗时；不能用它验收性能、内存或 GC 竞争目标。

## 冻结模块的运行与工作堆成本

新增入口使用上一轮冻结的 Sharpest/Rust release DLL，以原生 Rust 宿主进行七进程配对采样，再单独用 .NET 10.0.10 宿主观察 IAT 堆分配。无需重编被测模块；必须保留父档案 `benchmarks/results/2026-12-25-char-utf16-fastenshtein-win-x64/`，从仓库根执行：

```powershell
py -X utf8 eng/measure-fastenshtein-costs.py artifacts/my-fastenshtein-costs
py -X utf8 eng/analyze-fastenshtein-costs.py artifacts/my-fastenshtein-costs --worktree --damage-checks
py -X utf8 -O eng/analyze-fastenshtein-costs.py artifacts/my-fastenshtein-costs --worktree --damage-checks
```

输出目录必须尚不存在，失败批次也保留。需要固定 SDK 10.0.302、运行时 10.0.10、Rust 1.98.1/LLVM 22.1.8 与 Windows MSVC 链接工具。入口先复核父档案及源码，锁定输入/调用次数/统计规则，构建两个宿主并确认编译/测试工具没有仍在运行；每个正式 worker 保留全部输出、QPC、CPU 计数器、实际 PID/地址/路径和执行顺序。带 `--save` 的分析仅能在尚无 verification/result.json 的目录执行一次。

20 个案例中 17 个非空案例构成等权主总体，三项空输入单列；二十项加总体共 21 项家族校正。CPU 时间为量化观测，保留零值。HeapSize/请求量与进程内存、GC 竞争及编译成本分别处理。本入口不运行新的完整编译器回归，FreshFullCompilerRegression=false，继承父档案经指纹确认的门禁；它也不提供 JIT/NativeAOT 或全语言达标结论。

本机正式批次及全部慢项见 [Fastenshtein 成本记录](../../docs/2026-12-25-Fastenshtein成本.md)。被冻结的独立检查器和 archive.json 保存在 `benchmarks/results/2026-12-25-fastenshtein-costs-win-x64/`；重放时不带 `--worktree` 可在后续源码变更后继续验证原始档案。

## 原始 C# JIT/PGO/NativeAOT 采用比较

新增入口保持同两份原生 DLL、原生宿主和二十组输入，同时编译直接包含固定上游 C# 静态文件的 .NET 宿主。主载体继续是原生 Rust 宿主；补充三个 .NET 配置各在同进程调用 Sharpest、Rust 与原始 C#。从仓库根执行，输出目录必须尚不存在：

```powershell
py -X utf8 eng/measure-fastenshtein-adoption.py artifacts/my-fastenshtein-adoption
py -X utf8 eng/analyze-fastenshtein-adoption.py artifacts/my-fastenshtein-adoption --worktree --damage-checks
py -X utf8 -O eng/analyze-fastenshtein-adoption.py artifacts/my-fastenshtein-adoption --worktree --damage-checks
```

必须保留 `benchmarks/results/2026-12-25-fastenshtein-costs-win-x64/` 及其父链，使用 SDK 10.0.302、运行时和 NativeAOT 工具包 10.0.10，已安装 Windows MSVC 工具。入口先锁定还原并构建，再固定四种载体轮转顺序，以七时间块/28 进程采样。两份 string 在整个进程期间固定，输入转换不计时，每次输出全部保留；记录实际托管分配、GC 次数、暂停和 CPU/QPC。

Rust 84 项与 .NET 147 项家族分别校正；较快 .NET 在每块每案例选择三个直接 C# 配置中的最小批中位数，不删空输入或慢配置。普通/-O 检查逐项重算已保存报告，拒绝伪造达标。默认不会手动 GC；PGO 的环境和预热次数可验证，正式 worker 没有逐方法层级认证，因此不能将其自动视作稳定态证据。

本机批次未通过 .NET 补充门槛，七项短/空调用较慢；GC 真实发生，完整失败和波动见 [Fastenshtein 采用成本](../../docs/2026-12-25-Fastenshtein采用成本.md)。冻结独立检查器在 `benchmarks/results/2026-12-25-fastenshtein-adoption-win-x64/sources/eng/`。该入口未测进程内存或 Sharpest/Rust 编译成本，未重跑完整编译器回归，也不验收全语言目标。


## 逐任务原生进程内存

[task-memory](task-memory/README.md) 从当前源码构建 Rust／Sharpest O0/O2 模块并验证完整功能与实际堆请求，再对全部46任务分别启动同一原生宿主的独立进程，记录加载、预热、工作和卸载阶段的内存分布。原始输入与结果按任务保留，空载control不用于跨进程相减。完整方法、只读记录审计与实际DLL重放命令见该协议；逐项结果和边界见[验证记录](../../docs/2026-12-29-Fastenshtein逐任务进程内存.md)。
