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

## 单值搜索配对计时

`compare.py` 使用 `probe.py prepare` 新建的父版与候选目录，复制并冻结两侧完整产物；不依赖仓库中的历史批次。准备时重新实际调用两侧 O0／O2 四库，核对同一输入、目标／工具链，以及 Rust 主对照的 `.text`。`host.rs` 以准确的三参数 C 函数指针调用单值搜索；没有通过双值函数类型调用单值导出。

```powershell
py -B -X utf8 benchmarks/index-of/probe.py prepare <parent-cli.dll> artifacts/single-parent
py -B -X utf8 benchmarks/index-of/probe.py prepare <candidate-cli.dll> artifacts/single-candidate
py -B -X utf8 benchmarks/index-of/compare.py prepare artifacts/single-parent artifacts/single-candidate artifacts/single-compare
py -B -X utf8 benchmarks/index-of/test-compare.py
py -B -O -X utf8 benchmarks/index-of/test-compare.py
# 停止全部构建和测试后，只执行一次正式批次。
py -B -X utf8 benchmarks/index-of/compare.py measure artifacts/single-compare
py -B -X utf8 benchmarks/index-of/compare.py verify artifacts/single-compare
py -B -O -X utf8 artifacts/single-compare/source/compare.py verify artifacts/single-compare
```

固定矩阵为 byte／char、15种长度，以及未命中／首位／中位／末位／首尾同时命中五种形状，共150项。每个原生进程载入候选、Rust SSE2、父版三个 DLL；七进程轮换加载顺序，12组样本按进程和样本轮换调用顺序。每项10次预热，批次数固定为 `clamp(524288/max(已知首匹配前缀长度,1),32,4096)`，不按观测耗时调节。全部计时返回值逐个检查，输入连同两端哨兵保持，宿主确认 CLR 未加载。

prepare 在计时前冻结策略及源码、编译器身份、工具版本和产物。measure 拒绝覆盖，verify 检查精确库存、实际启动参数／PID／加载顺序、完整矩阵和正时间样本，再重新实际调用两侧全部原生正确性矩阵。每进程取12个配对对数比的中位数，再跨七进程汇总；精确1,716种加权 bootstrap 组成计算区间。每个比较家族包含150单项与 all150／char75／byte75 三聚合，每个单侧 alpha=0.05/153。父版逐项及聚合上界≤1.03，Rust 各聚合上界≤1.10；Rust 单项上界>1.25完整保留。两个比较家族和上下界没有合并总体置信保证。

此协议没有 A/A 资格检查，短窗口包含外部调用、检查和计时成本；失败表示未满足采用证据要求，不据此断言所有程序的真实退化幅度。完整 CSV、语言、进程内存和 GC 补充验收仍须分别完成。一次未采用的整块终点候选及全部失败见[搜索整块终点验证](../../docs/2026-12-28-搜索整块终点验证.md)。
