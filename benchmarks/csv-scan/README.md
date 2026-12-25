# 同步 CSV 完整调用成本

该套件对照已有 `.sp` CsvBufferReader/Utf16String 与等价 Rust UTF-16 读取器。它测量已有部分迁移的实际成本，不把该 API 当作完整 TinyCsvParser 包采用完成。

每个 `csv_scan` 调用都复制同一外部 UTF-16 输入、创建读取器及初始范围，读取全部记录并消费全部字段，然后 Reset 和释放。借用模式在复用 scratch 中即时消费；拥有模式把独立字段保留到 EOF/Reset 后再消费。记录元数据、字段长度和所有码元参与相同的回绕 Int32 混合计算。双方使用相同范围初始容量、最大字段长度 scratch 和精确字段数预留提示，这些提示不由内核外的某一方独享。

固定主家族为 ASCII、中文、转义、多行、64 列宽记录和完整码元文本，各两档规模、两种模式，共 24 项。空输入两项和错误前缀两项作为独立诊断保留。计时前另对 159 个固定原始 CsvRow 输入和大型保存负载检查，共 174 组输入。原始 GetSpan/GetString/synchronous reader 给出完整字段，C# 执行相同 `.sp` 算法，Python 重算观察结果；实际原生 O0/O2 均核对相同完整调用。

从仓库根目录运行；输出必须是不存在的新目录：

```powershell
py -X utf8 eng/measure-csv-scan.py artifacts/my-csv-scan-run
py -X utf8 eng/analyze-csv-scan.py artifacts/my-csv-scan-run --worktree --output artifacts/my-csv-scan-run/analysis.json
```

测量入口固定继承 UTF-16 轮已通过 9,651 项测试和 39 个示例的编译器及源码指纹。新的 Git 提交可改变工作区程序集的 InformationalVersion，因此测量使用独立复制的冻结编译器，而不是以新构建程序集的不同哈希否定相同源码。该批没有改编译器，也不声称执行了新的完整语言门禁；新的测量接口仍分别经过原始 oracle、两档原生、实际堆及宿主核验。

七个独立原生宿主各运行十二批，固定种子交错案例和双方顺序。每个返回值存入预分配输出数组并在计时外逐项验证。加载、预热、堆观察和序列化均在计时外；输入复制、解析、字段保存/消费、Reset 和最终释放都在计时内。报告 28 个单项和三个预先声明聚合的 Bonferroni 单侧区间；进程是重采样单位，精确枚举 7^7 个有序重采样。

堆观察使用带正向控制的 HeapAlloc/HeapReAlloc/HeapFree IAT 钩子，两档优化均保存请求量、峰值存活、分配大小和清零标志。另一批 21 个独立原生进程使用 65,536 条转义记录的拥有模式，保留七阶段工作集、私有提交和系统高水位；空宿主保持同一输入。输出字段在一次调用内部存活，进程快照发生在调用边界，调用内部峰值用系统高水位及独立堆观察补充，不能把工作后当前工作集当作纯存活堆。

原始完整调用批次的结果、失败与适用范围见[专题记录](../../docs/2026-12-26-同步CSV完整调用成本.md)。后续 EOF/NoInlining 候选单独测量并保留非空小幅回退，见[内联边界记录](../../docs/2026-12-26-CSV空路径与内联边界.md)；两批原始样本不合并。正式封存的档案可只读重放：

```powershell
py -X utf8 eng/check-csv-scan.py benchmarks/results/2026-12-26-csv-scan-costs-measured-win-x64 --rerun-native --damage-checks
py -X utf8 -O eng/check-csv-scan.py benchmarks/results/2026-12-26-csv-scan-costs-measured-win-x64
```


归档中的大型 JSON/输入及超过 1 MB 的 compiler 依赖以无时间戳 gzip 保存；回放器透明读取输入，四份原生 DLL 不需要恢复依赖。若需要直接运行冻结编译器，复制到一个不存在的 artifacts 目录并仅解压副本：

```powershell
py -X utf8 -c "from pathlib import Path; import gzip,shutil; src=Path('benchmarks/results/2026-12-26-csv-scan-costs-measured-win-x64/compiler'); dst=Path('artifacts/csv-scan-compiler'); shutil.copytree(src,dst); [(p.with_suffix('').write_bytes(gzip.decompress(p.read_bytes())),p.unlink()) for p in dst.rglob('*.gz')]"
dotnet artifacts/csv-scan-compiler/sharpest.dll --help
```

恢复仅用于运行归档编译器；重新采样仍运行 measure 入口并使用全新结果目录。不要在冻结证据目录内解压或生成新的 analysis.json。

默认 Rust x86-64/O2/单代码生成单元/panic abort，无 LTO/PGO；Sharpest 使用已冻结 LLVM O2 配置。LLVM 版本及运行库差异随实际产物保存。完整输入/输出、实际 DLL、IR、反汇编、工具链与宿主均归档。本套件不测构建时间或补充 .NET GC 速度，也不覆盖完整语言、完整包、流/编码、跨主机或独立安全验收。
