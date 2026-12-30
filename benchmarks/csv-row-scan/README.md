# 实际 CsvRow 的完整调用成本

直接索引参数候选的三模块完整任务计时另见 `index-timing.py`，独立复核见 `index-audit.py`。本协议保留原28个任务，再加入两种规模×借用／拥有的四个注释任务，固定32项；三模块各两个角色，同一A/A对共用实际路径、HMODULE和导出地址。七个独立进程、十二样本、六镜像对，按全部A/A资格、Rust主门槛和父版保护判定。任何失败均保留，不自动采用候选。它不更改下文旧协议。结果与边界见[完整任务计时记录](../../docs/2026-12-30-直接索引参数完整任务计时.md)。

复核历史批次前须恢复独立归档；普通构建和模型测试不依赖该归档。以下每步使用全新输出目录并传入上一步实际清单SHA-256，不修改原包：

```powershell
py -3 -B -X utf8 benchmarks/csv-row-scan/index-timing.py prepare <已验证的CSV批目录> <新准备目录> --manifest-sha256 <CSV批清单SHA256>
py -3 -B -X utf8 benchmarks/csv-row-scan/index-timing.py preflight <准备目录> <新预检目录> --manifest-sha256 <准备清单SHA256>
py -3 -B -X utf8 benchmarks/csv-row-scan/index-timing.py time <预检目录> <新计时目录> --manifest-sha256 <预检清单SHA256>
py -3 -B -X utf8 benchmarks/csv-row-scan/index-timing.py verify <计时目录> --manifest-sha256 <计时清单SHA256>
py -3 -B -X utf8 benchmarks/csv-row-scan/index-audit.py <计时目录> --manifest-sha256 <计时清单SHA256>
py -3 -B -X utf8 -m unittest discover -s benchmarks/csv-row-scan -p 'test_index*.py'
```

准备步骤重新运行固定上游和C# oracle，原样复制已验证父版／索引候选／Rust的O2库，并保存原始清单、选定源码和构建记录。它不重新编译三个受测库，也不重新执行语言完整回归。预检调用未修改的42进程执行观察控制，再检查14个CSV进程和三个拒绝控制；正式批次另做七次检查及一个错误期望值控制。逐窗输出包含所有实际返回值的无损RLE、八哨兵、窗口外完整设置／计数快照和真实恢复后的footer。`verify`与独立标准库`index-audit.py`均只读回放；加`-O`不会关闭验证。独立审计器另有`test_index_audit.py`，不导入受测计时器重算函数。

`index-diagnose.py`只读诊断已冻结的三模块批次及原CSV代码归档，先核对完整清单，再加载原验证器；不启动目标、不新增样本、不改变原门槛。它保留全部32项／七进程／六家族的镜像配对、原始计数与地址，对照实际COFF／PE代码；B角色结果只作事后描述。详细范围与结论见[直接索引参数回退诊断](../../docs/2026-12-30-直接索引参数回退诊断.md)。需要恢复两个原独立归档：

```powershell
py -3 -B -X utf8 benchmarks/csv-row-scan/index-diagnose.py <计时批目录> <原CSV代码批目录> --batch-sha256 <计时清单SHA256> --code-sha256 <CSV清单SHA256>
```

对任意两个明确编译器版本做全新原生复核，可用 `recheck.py`。该入口不读取历史结果目录，需提供实际旧／新CLI：

```powershell
py -X utf8 benchmarks/csv-row-scan/recheck.py prepare <before-cli.dll> <after-cli.dll> artifacts/csv-row-recheck-new
py -X utf8 benchmarks/csv-row-scan/recheck.py measure artifacts/csv-row-recheck-new
py -X utf8 benchmarks/csv-row-scan/recheck.py verify artifacts/csv-row-recheck-new
py -O -X utf8 benchmarks/csv-row-scan/recheck.py verify artifacts/csv-row-recheck-new
```

prepare要求全新目录，重新执行固定上游字段oracle和相同`.sp`的C#值参考，Python重算原始字段折叠；生成174组原始输入、348个完整调用配置，构建before／after／Rust的O0／O2库，执行2,088个原生正确性结果，并对28种计时输入逐库做带17 B正校准的实际堆观察。大型65,536记录保存在正确性矩阵中，该复核入口不对它新增进程内存测量。

measure直接复用`csv-scan/host/main.rs`原生宿主，逐进程轮转after/Rust及after/before两种比较，各7个独立进程；每进程10次预热、12组交错样本。before不是Rust，宿主中的Sharpest/Rust是两个历史槽位名，实际模块路径、导出地址和指纹决定其身份。完整保留每个计时返回值、QPC／CPU、实际PID／创建时间和原生地址；不与构建或测试同时计时。

每个比较单独按28项和main24／borrow12／owned12三个聚合的31项家族校正；精确枚举7进程bootstrap。after/before逐项及聚合上界不超过1.03，after/Rust不超过1.10；只有对应上界小于1才报告收益。完整保留`acceptance_failures`，验证命令成功不表示性能门槛全部通过，不重采到通过。prepare生成的流程文件仅用于绑定实际源码和产物，完整工程门禁需要另外执行并验证，不能靠标记文件代替。

verify只读重放所有正确性结果、原始字段折叠、实际资源模型、正校准、输入和DLL身份、14个实际进程及全部计时返回值，重新计算统计；Python`-O`不关闭验证。沿用下文的完整任务定义，输出哈希消费所有码元但不是无碰撞的完整字段编码；字段接口的全值测试另行保留。本复核入口不新增进程总内存、构建成本、GC或完整语言验收。

如只需保护准备阶段的结果和资源，可在 prepare 后执行 `py -B -X utf8 benchmarks/csv-row-scan/recheck.py verify-prepared <directory>`，并以 `-O` 再复核一次。该入口重放同一完整正确性、输入身份、校准和资源模型，报告 `timed:false`；不要求计时文件，也不构成性能验收。原有 verify 继续先执行这些检查，再重放实际时序。

本套件从真实 CsvBufferReader 构造 CsvRow，分别即时消费 GetSpan 和保存全部 GetString 返回值至 EOF/Reset 后消费。读取器、行接口、Utf16String 和集合均使用项目实际源码；计时包含输入复制、全输入解析、每条行构造、全部字段码元混合、存储及最终释放。没有把 selector 逐码元探针作为调用成本。

Rust 是主对照，使用等价 Reader、Row、Box<[u16]> 和 Vec。两个补充对照为当前编译器构建的旧字段接口，以及冻结的 EOF 优化之前版本。前者衡量新增行接口的采用成本，后者单独跟踪历史回退；二者都不能替代 Rust 目标。原有基准和冻结产物保持原样。

```powershell
# 第一阶段：构建、原始 C# oracle、O0/O2 正确性与真实堆观察
py -X utf8 eng/csv-row-scan.py benchmarks/results/my-row-scan

# 第二阶段由完整门禁驱动创建 gate/complete.json 后运行
py -X utf8 eng/csv-row-scan.py benchmarks/results/my-row-scan --measure

# 只读复核；--rerun 可回放六个归档原生 DLL 的全部完整调用
py -X utf8 eng/check-csv-row-scan.py benchmarks/results/my-row-scan --gate --measured --rerun
```

使用全新目录。测量阶段应由已完成同一源码快照门禁的驱动启动，入口以 gate/complete.json 作为流程标记；独立复核器还会核对完整 TRX、源码前后指纹与父批执行，标记本身不能作为通过证据。本轮驱动与完整输入指纹保存在冻结档案 verification 中。项目 .NET 运行时为 10.0.10；Rust、LLVM、MSVC、硬件和电源信息随产物保存。C# 是原始行为 oracle，不是此套件的 GC 性能对照。

主家族为六类文本 × 两种规模 × 两种消费模式，共 24 项，另保留两个空输入和两个错误前缀诊断。完整正确性另包括 159 组原始字段输入和大型保存任务，共 174 组输入、348 个完整调用配置。C# 直接使用固定上游方法输出完整字段值；本套件的混合校验和逐码元消费，不代表不存在哈希碰撞，字段接口的完整值差分另见 [CsvRow 基准](../csv-row/README.md)。

每个比较家族使用七个独立原生宿主进程、十二批、十次预热，案例和双方顺序固定种子交错，三个家族的执行先后按进程索引轮转。所有被计时返回值逐个保存并在计时外核对；宿主记录无 CLR、实际模块地址和导出地址。用进程配对的样本对数比中位数，精确枚举七进程的 7^7 次重采样；28 单项加三个聚合分别作 Bonferroni 单侧区间。各比较家族分别校正，不宣称跨家族合并置信水平。

大型拥有任务使用 65,536 条转义记录。堆观察在独立模块 IAT 钩子中完成并有 17 B 正向校准；两档优化、三种当前实现各核对 29 个任务。另一批空宿主、Sharpest 行接口、Rust、当前字段接口各七个独立原生进程记录七个阶段的工作集/私有提交与高水位。快照发生在调用边界；调用内存活峰值由独立堆观察和系统高水位补充，不能把调用后工作集当成存活字段 payload，也不从空宿主作机械扣除。

构建成本另用七对交错独立进程，对同一完整任务发射原生 DLL 与 IR/汇编。OS/工具缓存已由准备阶段预热，计入进程启动、Sharpest 的 .NET 宿主/JIT 或 rustc 启动、分析、优化与链接；不计依赖还原。源码规模和宿主架构不同，此数据只描述该工作负载，不证明冷构建、增量或大型工程目标已经完成。

机器码来自实际 DLL，导出 `.pdata` 范围与全部 `.text` 分开说明，不把函数大小当速度。完整包、泛型映射、流/编码、GC 优势、跨平台与总体语言性能/内存/编译成本仍待分别验收。
