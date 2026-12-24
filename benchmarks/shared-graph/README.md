# Shared-index graph

这个负载用 `List<Node>` / Rust `Vec<Node>` 连续存放节点，以索引表示共享边。它测量图的构建、两条边的间接读取、校验和与释放；不是一般共享对象或引用计数实现。Sharpest 输入为 `Kernels.sp`，C# 文件是测量辅助程序。

构建并冻结新的正确性、布局和堆观察批次：

```powershell
.\eng\shared-graph.ps1 -OutputDirectory benchmarks/results/<新的批次名>
.\eng\measure-shared-graph.ps1 -InputDirectory benchmarks/results/<新的批次名>
py -X utf8 eng/analyze-shared-graph.py benchmarks/results/<新的批次名> --verify
.\eng\inspect-codegen.ps1 -NativeDirectory benchmarks/results/<新的批次名>/native
py -X utf8 eng/verify-shared-graph.py benchmarks/results/<新的批次名> --save
```

`shared-graph.ps1` 需要项目固定的 Windows x64 原生工具链。采样入口需要 PowerShell 7 / .NET 和 Python；它读取归档 `native` 目录中的 DLL，不依赖 `artifacts`。`process-sampling/provenance.json` 记录基线汇总和测量源码的 SHA-256。每次采样启动 14 个独立进程，按七组成对块交错运行；使用参数列表传递带空格的路径。完成后自动以独占创建方式写入 `analysis.json`，已有采样目录会报错。

历史批次的复核不需要重新编译、加载原生 DLL或安装 MSVC：

```powershell
py -X utf8 eng/analyze-shared-graph.py benchmarks/results/2026-12-24-shared-graph-win-x64-timing --verify
py -X utf8 eng/verify-shared-graph.py benchmarks/results/2026-12-24-shared-graph-win-x64-timing --verify
py -X utf8 eng/test-shared-graph-analysis.py
```

旧计时目录通过追加的 provenance 引用同级 `2026-12-24-shared-graph-win-x64-verified` 冻结目录；复核或移动归档时须保留二者。旧的 14 份进程记录、测量源码快照和 `analysis.json` 保持原始字节。复核器重新计算逐个输出和成对统计，检查预热次数、宿主架构/运行时、PID、完成时间顺序、完整样本与所有冻结基线指纹。相同输入的 oracle 计算有缓存；每个输出仍逐个检查。指纹用于关联归档证据，不是对恶意重写整个归档的认证。

固定规模是 257、65,536、1,048,576 节点，每个进程各取 12 个样本，每样本调用 1,024、16、1 次。计时包含 C ABI 委托和输出写入，排除 DLL 加载、启动、预热、oracle 与 JSON 编码。统计先取进程内中位数，再计算七个成对耗时比的几何均值，并对进程块进行 20,000 次固定种子 bootstrap。各规模的单侧 95% 上界没有作三项联合校正，只作本机探索；不能据此宣布总体性能或内存验收。

已有批次、实际 DLL 反汇编和已知差异见 `../codegen/2026-12-24-shared-graph.md`。
