# Span 填充与清空对照

Rust 为主参照，Sharpest 的 Fill/Clear 与显式逐元素循环为同一编译器下的控制。二十个导出覆盖 int、byte、UTF-16 char、Copy Pair、int 清零、bool? 清空，以及 tiny、尾部 padding、嵌套和宽结构体。每次分配 length+2 项，完整初始化，写入中间视图，经禁止内联的折叠函数消费全部元素及两个哨兵，最后释放。

从仓库根目录执行，先完成正常编译器构建；Windows x64、MSVC 与 rustc 为额外探针依赖：

```powershell
dotnet build Sharpest.sln -c Release --no-restore
py -B -X utf8 benchmarks/span-fill/study.py prepare src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll artifacts/span-fill-new
py -B -X utf8 benchmarks/span-fill/study.py verify artifacts/span-fill-new
py -B -O -X utf8 benchmarks/span-fill/study.py verify artifacts/span-fill-new
```

输出目录必须不存在。脚本保存 O0/O2 源码、编译器与宿主身份、完整返回值、实际 IAT HeapAlloc/HeapFree 观察、校准、IR和反汇编；普通克隆可从输入重新构建，不需要历史结果。340 组输入经独立 Python oracle 核对全部返回，随后重新加载六库复算。每侧 40,800 个记录返回、同数重新调用返回及 40,806 份校准／堆观察。每次只有一个精确大小的缓冲区，检查累计／峰值请求、分配次数与释放平衡；允许实际 flags 0／8 差异，并在结果中保留。

观察范围为目标模块请求的用户缓冲区，不包含分配器元数据或进程总内存。对象符号区间可能含对齐、跳板；应检查实际 worker，不能由字节长度推导性能。早期十二导出批次见 [Span 填充与清空](../../docs/2026-12-27-Span填充与清空.md)，扩展矩阵与候选采用决定见 [小结构体填充](../../docs/2026-12-27-小结构体填充.md)。

## 完整调用计时

需要实际父版 CLI；分别 prepare 到不同的全新目录。冻结政策、源码和产物身份后只运行一批，不与构建、测试或资源观察并行。宿主为独立原生 Rust EXE，被测三库为父版 Sharpest O2、候选 Sharpest O2 和 Rust O2：

```powershell
py -B -X utf8 benchmarks/span-fill/study.py prepare <before-cli.dll> artifacts/span-fill-before
py -B -X utf8 benchmarks/span-fill/study.py prepare <after-cli.dll> artifacts/span-fill-after
rustc benchmarks/span-fill/timing-host.rs --edition=2024 -C opt-level=3 -C panic=abort -C target-cpu=x86-64 -o artifacts/span-fill-host.exe
py -B -X utf8 benchmarks/span-fill/timing.py run artifacts/span-fill-before/sharpest-o2.dll artifacts/span-fill-after/sharpest-o2.dll artifacts/span-fill-after/rust_o2.dll artifacts/span-fill-host.exe artifacts/span-fill-timing
py -B -X utf8 benchmarks/span-fill/timing.py verify artifacts/span-fill-timing
py -B -O -X utf8 benchmarks/span-fill/timing.py verify artifacts/span-fill-timing
```

固定二十导出 × 长度 0、1、7、17、257、4096、65536，共 140 项；偶长度 seed 为 Int32.MinValue，奇长度为 Int32.MaxValue。每批调用次数为 clamp(1048576/max(length,1),32,262144)。七个独立原生进程、八次预热、十二组配对打乱样本，三库加载顺序轮转。计时包含每次分配、完整初始化、填充、完整消费和释放，排除进程启动、加载、预热、核对和序列化；宿主记录实际进程、模块和导出地址、无 CLR、QPC／CPU。全部实际返回值在计时后无损 RLE 保存并独立重放，不只保留校验和。

先取每进程十二个配对对数比中位数，再在七进程间取几何平均；聚合等权其所属项目。精确枚举 1,716 个多项组成，权重合计 7^7，每个比较按 140 单项和 all／target／control 三聚合作单侧 alpha=0.05/143 校正，各比较独立，不宣称跨比较联合覆盖。

target 为 pairs、tiny、padded、nested 的 API，共 28 项；其余 112 项为 control，包含显式循环、标量及 wide 回退。候选采用要求：

- 所有 after/before 单项和三个聚合上界 ≤1.03。
- 所有 target after/Rust 单项和 target 聚合上界 ≤1.10。
- target after/before 聚合上界 <1。
- 最终生产完整语言门禁通过，实际 CSV 的父版／候选 O0/O2 `.text` 和全部 56 对堆观察相同。

`verify` 成功表示证据可重放；是否采用必须读取 `acceptance_failures`。完整保留其他 Rust 差距 `rust_case_gaps`，不以 target 达标声称所有任务或整个语言达到 Rust。不因失败重采、删项或放宽门槛。CSV 此处只核对实际代码与资源，不计时；可用 [verify-prepared](../csv-row-scan/README.md) 独立重放。所有生成文件留在忽略目录，不新增进程总内存、GC 或编译速度结论。


## 两个 Rust 堆初始化对照

当前study.py默认构建并完整校验六库：Sharpest、原零值数组再覆盖Rust、以及reference-from-iter.rs的迭代器直接构造Rust，各O0／O2。新写法仅将十处完整初始化换成map／collect到Vec后转boxed slice；布局、输入、Fill／显式循环、禁止内联的完整消费及释放保持。每个实现都须满足完整返回和一次精确缓冲区请求的校验。历史四库批次使用自己的冻结脚本，不能用当前六库政策替代。

上文timing.py分别接收实际Rust DLL；对不同Rust写法使用不同的新输出目录，并在采样前冻结全部必过条件。例如完成新的before／after六库准备与核验后，迭代构造对照使用：

```powershell
py -B -X utf8 benchmarks/span-fill/timing.py run artifacts/span-fill-before/sharpest-o2.dll artifacts/span-fill-after/sharpest-o2.dll artifacts/span-fill-after/rust_from_iter_o2.dll artifacts/span-fill-host.exe artifacts/span-fill-iter-timing
py -B -X utf8 benchmarks/span-fill/timing.py verify artifacts/span-fill-iter-timing
py -B -O -X utf8 benchmarks/span-fill/timing.py verify artifacts/span-fill-iter-timing
```

该命令复用上文构建的原生计时宿主。两个Rust对照都需保留，不能只报告较慢写法。与栈任务的组合候选、首个Fill候选的失败及最终选择见[结构体缓冲区打包](../../docs/2026-12-27-结构体缓冲区打包.md)。


## 固定 CPU 的精度模式

`timing.py run` 可追加 `--precise`，须用当前 `timing-host.rs` 重新构建宿主。默认模式保持七进程、十二组样本及原有政策；精度模式固定七进程、八预热、十六组配对打乱样本，测量线程固定逻辑 CPU 2（mask 4），结束后恢复原亲和性。设置失败则保留失败批次并终止，不静默换 CPU。实际元数据及每个样本首尾 CPU 均由 verify 核对。

任务、输入、每样本 Calls、加载轮转、原速度阈值及逐进程重采样方法保持；另要求全部 after/before 单项与聚合的 `upper/lower <= 1.03`。精度不足也阻止采用，不能删样本、追加采样或事后放宽。verify 从冻结计划读取配置，不需要再传开关。默认历史报告可用当前脚本重放，已有冻结批次仍保持原政策。

精度模式把 pairs／tiny／padded／nested 的 Fill **和显式循环**都纳入目标，共56项；其余84项继续作为控制，全部140项均受父版回退保护。默认模式的28项 Fill 目标保持，以兼容旧记录。

本模式要求另用 `csv-row-scan/recheck.py` 对同一父版／候选执行完整 CSV 时序，即使其机器码相同也必须测量；CSV沿用自身七进程、十二样本政策，不宣称它已固定 CPU。CSV每项和聚合须满足原Rust／父版阈值，实际堆资源行还须保持一致。两种堆Rust初始化写法都保留，并在首次采样前冻结联合采用要求；所有原始返回值及失败必须保留。当前结果、回退与复现见[普通结构体存储](../../docs/2026-12-27-普通结构体存储.md)。


## 相同 DLL 的 A/A 校准

`calibrate.py` 使用同一份 Sharpest DLL 的两个完整字节副本作为 before／after，保留独立路径、实际加载地址和 Rust 第三库。它只诊断测量偏差及精度，不用于证明生产优化变快。先按上文 study.py 生成并核验当前库，再运行：

```powershell
py -B -X utf8 benchmarks/span-fill/calibrate.py run artifacts/span-fill-before/sharpest-o2.dll artifacts/span-fill-before/rust_from_iter_o2.dll artifacts/span-fill-host.exe artifacts/span-fill-aa
py -B -X utf8 benchmarks/span-fill/calibrate.py verify artifacts/span-fill-aa
py -B -O -X utf8 benchmarks/span-fill/calibrate.py verify artifacts/span-fill-aa
```

在首个样本前保存 A/A 政策、脚本及输入指纹；原生配置为上文固定 CPU 的 precise 模式。七进程、八预热、十六组配对样本、140 任务和全部实际返回值校验保持。校准要求全部 after/before 单项及三个聚合的区间都处于 `[1/1.03, 1.03]`，且 `upper/lower <= 1.03`；另外列出区间未覆盖 1 的方向及逐进程比值。区间仍沿用原有逐比较／逐尾校正，不声明双尾或跨比较的联合覆盖。

`calibrated` 与 `calibration_failures` 是 A/A 结论。`original_optimization_report` 完整保留 timing.py 的原生报告、原优化条件失败和 Rust 差距；其要求严格改善的条款本来就不适合相同代码，不能把它当作校准算法错误。A/A 不执行 CSV 时序，也不作生产优化采用决定；原报告内面向优化采用的 CSV 要求没有因此被放宽。校准通过也不替代独立候选、其他任务或完整语言的验收。失败后保留整批，不删项或重采。具体结果与边界见[Span 反转与 A/A 校准](../../docs/2026-12-27-Span反转与AA校准.md)。
