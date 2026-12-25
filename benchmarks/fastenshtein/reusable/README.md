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
