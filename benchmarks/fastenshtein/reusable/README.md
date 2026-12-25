# 可复用 Fastenshtein 正确性与资源验证

Sharpest 接入普通实例方法和显式只读接收者，使可复用工作行算法可用。Rust 是主要原生对照：以拥有型 Vec<u16> 保留输入，以 Vec<i32> 复用工作行。原始上游 C# 实例类是迁移语义补充对照。本入口验证正确性、借用与资源行为，不采集耗时或进程内存。

完整重建需要项目构建环境、Python、Rust 的 x86_64-pc-windows-msvc 工具链，以及先运行最终专项：

```powershell
dotnet test tests/Sharpest.Compiler.Tests -c Release --filter "FullyQualifiedName~InstanceMethodTests|FullyQualifiedName~ReusableFastenshteinTests|FullyQualifiedName~StackProbeTests" --logger "trx;LogFileName=receivers-final.trx" > artifacts/receiver-final.log
py -X utf8 eng/reusable-fastenshtein.py benchmarks/results/unique-reusable-run
```

收集器复制实际存在的准备阶段日志/TRX，将缺失项单独记入 unavailable.json；从干净检出重建不会要求伪造历史失败。最终专项的 TRX 必须先按上述命令生成。正式可搬迁重放不依赖本机 artifacts：

```powershell
py -X utf8 benchmarks/results/2026-12-25-instance-reusable-fastenshtein-win-x64-verified/sources/eng/verify-reusable-fastenshtein.py benchmarks/results/2026-12-25-instance-reusable-fastenshtein-win-x64 --damage-checks
```

固定语料包括空输入、ASCII、中文、组合文本、NUL、全部单 UTF-16 码元和变长随机输入。每个实例在三轮中依次比较查询、存储原文和空串，检查工作行重置。原始 C# 保存每个长度和九个距离值；四种 native 配置保存逐输入 checker 状态，wrapper 内逐个检查九个距离。native 状态记录不等于九个结果值的完整外部导出记录。独立重放使用完整二维矩阵 oracle 检查原始 C# 数值，确认所有 native checker 成功并通过故意错误预期值校准。

实际分配/释放由 ArrayResourceTests 的手写轨迹在 O0/O2、常规和强制搬迁四条路径验证；当前可复用模块没有 realloc。它覆盖空对象、创建后修改原输入、重复查询及两个独立实例。模块 char[] 副本和 int[] 工作行的额外对象布局仍需与 Rust 分别计量；这些证据不证明 Rust 性能或整体内存达标，也不消除前轮 .NET 短调用慢项。
