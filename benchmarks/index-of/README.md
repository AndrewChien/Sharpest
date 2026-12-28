# 单值搜索与 Rust 代码对照

探针从当前源码构建 Sharpest／Rust O0、O2 四个实际 DLL。Sharpest 使用 `IndexOf(value)`；Rust 同时提供有界 SSE2 内核及普通 iterator 的 `position`。主对照为 Rust SSE2；不使用 .NET JIT／NativeAOT 作为主要代码质量目标。

```powershell
py -B -X utf8 benchmarks/index-of/probe.py prepare src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll artifacts/index-of-probe
py -B -X utf8 benchmarks/index-of/probe.py verify artifacts/index-of-probe
py -B -O -X utf8 artifacts/index-of-probe/source/probe.py verify artifacts/index-of-probe
```

输出目录须为新目录。冻结源码、CLI 依赖指纹、目标／工具链、实际同次 IR／对象／DLL／反汇编和完整返回值摘要；verify 核对全部库存后重新调用实际四库。byte／char 分别覆盖长度0至67、四种偏移、每个首匹配位置、尾部第二匹配、空来源及高位截断，逐次检查来源字节未变。受保护页、全部码元及资源轨迹由编译器测试覆盖。

Windows x64、x86-64 CPU，显式禁用 SSE3／SSSE3／SSE4.1／SSE4.2／AVX／AVX2／BMI1／BMI2；SSE2 基线相同，LLVM 大版本仍可能不同。Sharpest 导出保留既有指针／长度形状检查，Rust unsafe 导出的有效参数由调用方保证；两者只在有效输入域比较。probe 不计时，不据代码大小或指令相似度宣称性能、内存或编译速度达标。过程与二进制留在忽略目录；逐轮观察写入 docs。

## CsvRow 长片段长度候选

`CsvRowLengthCandidate.sp` 是独立实验源码，仅改变 CsvRow.UnescapedLength。剩余不少于32码元时以 IndexOf 查找转义符；首命中偏移小于16时退回原标量循环，其余情况跳过长普通片段。未匹配时一次计入余长。短／密集片段、转义对、末端未配对转义和原 flag 优先级保持。本候选因原保护集8项、长字段集3项父版保护失败而未采用；详情见[验证记录](../../docs/2026-12-28-CSV长字段长度搜索.md)。

完整调用使用已有 CSV 探针；before 从明确 Git 版本读取，after 只替换该方法，Rust 同时采用等价有界 SSE2 长度搜索和已接通的换行搜索。两套矩阵各保留原始上游 oracle、C# 迁移对照、348个 O0/O2 全调用配置及实际堆检查：

```powershell
py -B -X utf8 benchmarks/index-of-any/csv-study.py prepare <cli.dll> <cli.dll> <新目录> --before-revision 53cdc16 --same-reader --row-length-scan
# 独立长字段集合；使用另一个新目录。
py -B -X utf8 benchmarks/index-of-any/csv-study.py prepare <cli.dll> <cli.dll> <长字段新目录> --before-revision 53cdc16 --same-reader --row-length-scan --long-fields
py -B -O -X utf8 benchmarks/index-of-any/csv-study.py verify-prepared <新目录>
# 等待全部构建和测试结束，再对两套目录顺序执行。
py -B -X utf8 benchmarks/index-of-any/csv-study.py measure <新目录>
py -B -X utf8 benchmarks/index-of-any/csv-study.py verify <新目录>
```

原保护集28项保持；长字段集为六类文本×两规模×两消费模式，另保留两个空输入和两个错误前缀诊断。六类为末端转义、稀疏、密集、未配对／自定义转义、混合码元和边界。每套各7进程 after/Rust 及7进程 after/before，沿用每家族31项校正、父版上界≤1.03、Rust上界≤1.10；两个集合都须通过，不剔除不利项，不改变门槛或重采到通过。校验器的可选语料参数仅由显式实验入口传入，原 recheck.py 默认语料与协议保持。

`verify-prepared`／`verify` 对长度候选还会重新实际调用六个 DLL，并核对来源字节；计时返回值逐个核验。完整字段码元与 scratch 哨兵另由编译器测试对固定上游实现比较。调用中的字段折叠不是无碰撞证明；局部采用不替代进程内存、GC、编译速度或整体语言验收。

oracle／堆宿主的项目依赖可能重建传入的 CLI。准备入口在这些依赖构建完成后记录 driver／compiler／ownership 指纹，并在每次 native 构建前后核对不变。对应回归可分别运行 `py -B -X utf8 benchmarks/index-of-any/test-csv-study.py` 与 `py -B -O -X utf8 benchmarks/index-of-any/test-csv-study.py`。
