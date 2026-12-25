# 可复用 Fastenshtein 正确性与资源验证

Sharpest 接入普通实例方法和显式只读接收者，使可复用工作行算法可用。正式模块使用拥有型 struct，赋值和值传参移动其拥有的两份数组。Rust 是主要原生对照：以拥有型 Vec<u16> 保留输入，以 Vec<i32> 复用工作行。原始上游 C# 实例类是迁移语义补充对照。下述正确性入口验证借用、资源轨迹和实际 DLL 堆调用，不采集耗时或进程内存；独立原生计时入口见末节。

完整重建需要项目构建环境、Python、Rust 的 x86_64-pc-windows-msvc 工具链，以及先运行最终专项：

```powershell
New-Item -ItemType Directory -Force artifacts | Out-Null
dotnet test tests/Sharpest.Compiler.Tests -c Release --filter "FullyQualifiedName~InstanceMethodTests|FullyQualifiedName~ReusableFastenshteinTests|FullyQualifiedName~StackProbeTests" --logger "trx;LogFileName=owned-reusable-final.trx" > artifacts/owned-reusable-focused.log
dotnet test tests/Sharpest.Compiler.Tests -c Release --no-build --no-restore --filter "FullyQualifiedName~ArrayResourceTests" --logger "trx;LogFileName=owned-reusable-resources.trx" > artifacts/owned-reusable-resources.log
py -X utf8 eng/reusable-fastenshtein.py benchmarks/results/unique-reusable-run
```

收集器复制上述准备阶段日志/TRX，重建原始 C# 和四种 native 配置，观察三个 release DLL 的实际堆调用，再运行新的完整门禁。旧 class DLL 从上一轮冻结档案读取，核对固定清单指纹后复制入新档案；历史原件保持不变。正式可搬迁重放不依赖本机 artifacts：

```powershell
py -X utf8 benchmarks/results/2026-12-25-owned-reusable-fastenshtein-win-x64/sources/eng/verify-reusable-fastenshtein.py benchmarks/results/2026-12-25-owned-reusable-fastenshtein-win-x64 --damage-checks
```

上一轮 class 版本请使用其自身冻结脚本，脚本路径与档案参数均为 `benchmarks/results/2026-12-25-instance-reusable-fastenshtein-win-x64-verified` 下的对应位置。

固定语料包括空输入、ASCII、中文、组合文本、NUL、全部单 UTF-16 码元和变长随机输入。每个实例在三轮中依次比较查询、存储原文和空串，检查工作行重置。原始 C# 保存每个长度和九个距离值；四种 native 配置保存逐输入 checker 状态，wrapper 内逐个检查九个距离。native 状态记录不等于九个结果值的完整外部导出记录。独立重放使用完整二维矩阵 oracle 检查原始 C# 数值，确认所有 native checker 成功并通过故意错误预期值校准。

实际分配/释放由 ArrayResourceTests 的手写轨迹在 O0/O2、常规和强制搬迁四条配置验证；当前可复用模块没有 realloc，因此本模块没有实际触发搬迁。它覆盖空状态、创建后修改原输入、重复查询、独立实例、移动传参、覆盖释放、ref 恢复、嵌套移动和只读临时值。

`heap-host` 复用既有 IAT 观察器，仅截获目标 DLL 的 HeapAlloc/HeapFree/HeapReAlloc，先以 17 B 分配/释放做正校准。73 个输入覆盖长度 0/1/3/8/64/256/257/1024、空/相同/不同查询和 0/1/7/100 轮。独立复核比较请求量、HeapSize、flags、释放、残留及故意错误预期；原生 checker 的三次距离调用范围与正确性测试相同。宿主固定使用 .NET 10.0.10，宿主托管分配不计入目标 DLL 的堆统计。该观察不测 allocator 元数据、提交页、工作集、耗时或 GC 竞争，不能证明整体内存和运行性能达标，也不消除前轮 .NET 短调用慢项。


## 原生创建与复用成本

独立计时入口使用已经冻结的新 Sharpest struct、Rust 与旧 Sharpest class DLL。旧 class 同样是 Sharpest 原生产物，不是 GC/.NET 基线。要求保留 `benchmarks/results/2026-12-25-owned-reusable-fastenshtein-win-x64/` 父档案，需要 Python 标准库、Rust Windows MSVC 工具链、PowerShell 和本机 .NET 10.0.10；核心编译器与被测 DLL 不重建。

从仓库根执行，输出目录必须尚不存在，`--save` 只能执行一次：

```powershell
py -X utf8 eng/measure-reusable-fastenshtein-costs.py artifacts/my-reusable-costs
py -X utf8 eng/analyze-reusable-fastenshtein-costs.py artifacts/my-reusable-costs --worktree --save
py -X utf8 eng/analyze-reusable-fastenshtein-costs.py artifacts/my-reusable-costs --worktree --damage-checks
py -X utf8 -O eng/analyze-reusable-fastenshtein-costs.py artifacts/my-reusable-costs --worktree --damage-checks
```

20 组文本各执行 1/16 轮，共 40 项；每次 wrapper 创建、复制输入，每轮进行查询/原文/空串三次距离计算及检查，退出时释放。计时包含这些工作与输出存储，不能当作单独 DistanceFrom 调用的耗时。七个独立原生进程各保留 12 个随机交错样本、每次 checker 状态、实际路径/地址、PID、QPC 与 CPU 计数；故意错误预期值校准必须返回 2。

全部 40 项均进入等权主总体，含空输入；34 项非空总体仅供诊断。Rust 与旧 class 两个 42 项家族分别校正。输入和调用次数、统计规则在计时前固定，不按结果删项或调整权重。编译/测试非 nodemode 进程会阻止采样；既有 nodemode 工具进程前后身份或累计 CPU 改变时，保留记录但不判探索门槛通过。快照不能证明绝对无后台活动，量化零 CPU 和调度迁移均保留。

同一批 40 案例另用冻结 IAT 宿主观察实际堆，和计时不重叠。父档案、源码/DLL 指纹及继承的完整门禁由独立分析器复核；FreshFullCompilerRegression=false，不把本轮工具验证写成新完整编译器回归。

正式批次及全部慢项见[运行成本记录](../../../docs/2026-12-25-可复用Fastenshtein运行成本.md)，冻结目录为 `benchmarks/results/2026-12-25-reusable-fastenshtein-costs-win-x64/`。后续源码变更后，从仓库根使用冻结脚本、不带 `--worktree` 重放：

```powershell
py -X utf8 benchmarks/results/2026-12-25-reusable-fastenshtein-costs-win-x64/sources/eng/analyze-reusable-fastenshtein-costs.py benchmarks/results/2026-12-25-reusable-fastenshtein-costs-win-x64 --damage-checks
```

归档内 `verification/ordered-bootstrap.py` 可另用 NumPy 全有序枚举核对 84 组统计量。主重放不依赖 NumPy 或 artifacts。此批没有 .NET JIT/NativeAOT、GC 竞争、进程总内存和构建成本结论，也没有完整语言验收结论。

## 分支布局修正的独立批次

后端固定分支边界对齐后，以默认 Rust 为主对照，另保留相同调优的 Rust 与旧 Sharpest struct。本轮新执行完整编译器门禁、O0/O2 全语料和实际堆检查，并补充整数、Copy struct、数组的八项运行对照；详见[分支边界对齐与可复用热循环](../../../docs/2026-12-25-分支边界对齐与可复用热循环.md)。

首批目录 `benchmarks/results/2026-12-25-reusable-branch-layout-win-x64/` 的前后工具身份不一致，环境门槛未通过，全部证据与失败结果保留。有效运行复测位于 `benchmarks/results/2026-12-25-reusable-branch-layout-clean-win-x64/`，继承首批 370 个不可变文件，沿用相同映像、输入、计划与权重，前后工具快照均为空。复测只重做运行观察，没有重建编译器或重跑完整门禁；6,933 项测试与 30 个示例按本轮首批新门禁计一次。主验证器的 `FreshFullCompilerRegression=true` 指向该同轮证据，`repetition.json` 的 `FreshFullGateReexecuted=false` 限定复测范围。

从仓库根执行只读重放，不依赖 artifacts，但需保留首批及仓库中的两个父档案。主验证与复测继承验证需要一起运行：

```powershell
py -X utf8 benchmarks/results/2026-12-25-reusable-branch-layout-clean-win-x64/sources/eng/verify-reusable-branch-layout.py benchmarks/results/2026-12-25-reusable-branch-layout-clean-win-x64 --damage-checks
py -X utf8 -O benchmarks/results/2026-12-25-reusable-branch-layout-clean-win-x64/sources/eng/verify-reusable-branch-layout.py benchmarks/results/2026-12-25-reusable-branch-layout-clean-win-x64 --damage-checks
py -X utf8 benchmarks/results/2026-12-25-reusable-branch-layout-clean-win-x64/protocol/repeat-reusable-branch-layout.py benchmarks/results/2026-12-25-reusable-branch-layout-win-x64 benchmarks/results/2026-12-25-reusable-branch-layout-clean-win-x64 --verify
```

首批可使用首批自身的 `sources/eng/verify-reusable-branch-layout.py` 和首批目录参数重放，仍返回环境门槛失败。不得因命令成功就将 `ExploratoryDefaultRustThresholdPassed=false` 写成性能通过。

重新采集入口为 `eng/measure-reusable-branch-layout.py <全新输出目录>`，随后用 `eng/verify-reusable-branch-layout.py <输出目录> --worktree --save` 写入唯一一次统计结果。它固定本轮单点后端改动和父对照，要求相同工具链，且 `artifacts/reusable-hotloop-preparation` 已含受控预试及同样对齐的 Rust。清理工作区后可从首批 `preparation` 恢复该目录，已有目录不得覆盖；这会恢复冻结准备产物，不会重新执行预试。后续编译器发生其他改动时应建立新的采集契约，历史结果继续使用档案内脚本重放。

若一次新的首批因声明的环境门槛失败，`eng/repeat-reusable-branch-layout.py <首批目录> <全新复测目录>` 仅复制不可变证据、重做运行观察并要求前后空工具快照；随后仍需统计与上述两类重放，不将继承门禁称为复测重新执行的门禁。

归档中的 `verification/compare-layout.py` 重放有限的指令序列比较；`verification/ordered-bootstrap.py` 可用 NumPy 独立检查统计枚举。二者均不替代主验证器对真实输出、加载地址、计时顺序、堆、门禁和文件清单的检查。默认 Rust 主总体探索通过仍保留五个 Rust 慢项，旧版对照的短调用约 1.7% 和补充整数数组约 0.6% 回退；完整语言与内存、GC 目标尚未验收。

## 空值清理的独立批次

发布后端在分配消除和存储复用之后内联释放函数的空值判断，非空释放保留共享函数。模块算法和输入不变，默认 Rust 为主对照，上一轮启用分支对齐的 Sharpest struct 为 Prior；主比较七个原生进程，另有八项 CPython/ctypes 补充内核。完整机制、失败候选和实际结果见[空值清理与可复用路径](../../../docs/2026-12-25-空值清理与可复用路径.md)。

首次 `2026-12-25-nullable-drops-win-x64` 为恢复脚本原有换行符而主动中止的准备批，仅有部分测试结果，没有计时，不计为完整门禁。第二次 `2026-12-25-nullable-drops-verified-win-x64` 完整回归有两项追加差分断言失败，也未计时；修正测试以隔离两种独立优化后，第三次 `2026-12-25-nullable-drops-final-win-x64` 因新增 README 提交引起构建元数据/程序集指纹变化而主动中止，也未计时。最终采集先构建再冻结指纹，使用独立目录 `benchmarks/results/2026-12-25-nullable-drops-validated-win-x64/`；需保留本轮三次准备档案和仓库内的父档案链。从仓库根执行只读重放，不依赖 artifacts：

```powershell
py -X utf8 benchmarks/results/2026-12-25-nullable-drops-validated-win-x64/sources/eng/verify-nullable-drops.py benchmarks/results/2026-12-25-nullable-drops-validated-win-x64 --damage-checks
py -X utf8 -O benchmarks/results/2026-12-25-nullable-drops-validated-win-x64/sources/eng/verify-nullable-drops.py benchmarks/results/2026-12-25-nullable-drops-validated-win-x64 --damage-checks
```

重新采集入口为 `eng/measure-nullable-drops.py <全新输出目录>`，随后用 `eng/verify-nullable-drops.py <输出目录> --worktree --save` 写入唯一一次统计结果，再执行普通与 `-O` 损坏检查。工具固定本轮编译器及父对照，重新运行完整门禁、O0/O2 全语料和实际堆观察；采样前后列举的工具快照均须为空。要求相同构建环境及 `artifacts/reusable-null-cleanup-preparation` 中的冻结预试；清理后可从最终档案 `preparation` 恢复到尚不存在的该目录，不覆盖已有文件，也不将恢复写成重新预试。

补充内核的 `eng/branch-layout-regression.py --prepare --prior <父档案目录>` 可显式指定旧编译器来源，旧默认值保持不变；正式收集器固定使用上一轮分支对齐档案。历史结果始终使用各自冻结脚本，后续编译器修改应建立新批次。主统计上下界分别为单侧家族校正界；补充计时包含解释器/调用/输出存储，不并入主总体。此批没有 .NET JIT/AOT、GC 竞争、进程总内存和构建成本的新增结论。

## 独立原生进程内存与未采用候选

同一 Rust 原生宿主分别加载冻结的 Sharpest/Rust DLL，与空宿主各七进程对照；每进程保持相同的全部 40 案例输入，保存七阶段系统内存计数、完整 checker 状态、实际加载路径和导出地址。内存阶段不用于运行速度验收，不将目标堆请求或小额进程差额外推为完整内存达标。三个整体回退的后端候选均未采用；详细取舍见[进程内存与优化报告](../../../docs/2026-12-25-可复用模块进程内存与优化取舍.md)。

冻结最终批为 `benchmarks/results/2026-12-25-reusable-memory-validated-win-x64/`。首次 `2026-12-25-reusable-memory-win-x64` 在首次内存调用前因错误结构体长度断言失败；第二次 `2026-12-25-reusable-memory-verified-win-x64` 完成 21 个进程但被过严的末尾 QPC 规则拒绝。两批原始记录和失败重放均保留，最终批使用修正验证规则重新采集，不筛除相等时钟记录。

从仓库根执行只读重放，需保留三个内存档案及原有父档案链，不依赖 artifacts：

```powershell
py -X utf8 benchmarks/results/2026-12-25-reusable-memory-validated-win-x64/sources/eng/verify-reusable-memory.py benchmarks/results/2026-12-25-reusable-memory-validated-win-x64 --damage-checks
py -X utf8 -O benchmarks/results/2026-12-25-reusable-memory-validated-win-x64/sources/eng/verify-reusable-memory.py benchmarks/results/2026-12-25-reusable-memory-validated-win-x64 --damage-checks
py -X utf8 benchmarks/results/2026-12-25-reusable-memory-validated-win-x64/verification/independent-summary.py benchmarks/results/2026-12-25-reusable-memory-validated-win-x64
```

重新观察使用 `py -X utf8 eng/measure-reusable-memory.py <全新输出目录>`，随后 `py -X utf8 eng/verify-reusable-memory.py <输出目录> --worktree --save`、普通与 `-O` 损坏检查。入口会重建观察宿主，从固定父档案复制 DLL/输入并重做 21 个进程；编译器回归明确继承父档案，未重新执行。附带的拒绝候选来自 `artifacts/reusable-post-cleanup-preparation`，清理后可从最终档案 `rejected-probes` 恢复到尚不存在的该目录；恢复不表示重新执行探索，后续编译器或模块变更必须创建新批次。当前工具与证据不包含构建耗时、GC 比较或完整部署闭包验收。
