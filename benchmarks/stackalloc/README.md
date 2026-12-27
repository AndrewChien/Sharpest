# stackalloc 与 Rust 固定栈数组

主对照为 Rust。五条栈路径使用相同容量和元素布局：int／byte／char／Pair 各 259 个元素，大 int 缓冲区 32,769 个元素。两侧先做相同的显式输入检查，完整初始化每个元素、填充内部长度为 0–257 的切片，再由不内联函数消费整个缓冲区并返回完整 int32。显式堆控制采用同容量的 259 个 int；不把 API 增加或代码区间变短视为提速证明。

```powershell
dotnet build Sharpest.sln -c Release --no-restore
py -B -X utf8 benchmarks/stackalloc/study.py prepare src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll artifacts/stackalloc-study
py -B -X utf8 benchmarks/stackalloc/study.py verify artifacts/stackalloc-study
py -B -O -X utf8 benchmarks/stackalloc/study.py verify artifacts/stackalloc-study
```

prepare 必须使用新的输出目录。它保存源码、实际编译器、工具版本、六个 O0／O2 原生库、COFF／反汇编、完整返回值、实际模块堆请求和 17 B IAT 校准。Sharpest 两库、原有 Rust 零值数组再覆盖两库，以及 Rust array::from_fn 两库均完整验证；两个 Rust 版本保留相同显式堆控制。观察器用 .NET 10.0.10 宿主调用同一 C ABI，Rust 才是被比较实现；宿主启动不计入模块堆请求。verify 用独立整数 oracle 检查全部结果，重新调用全部输入并核对冻结指纹与资源计数。运行不依赖历史归档。历史归档使用其中冻结的同版脚本，不用当前六库政策替代旧四库政策。

study.py 不测时序、线程栈峰值、进程总内存或分配器元数据。Sharpest 动态栈分配和 Rust 固定数组的能力差异由语言测试覆盖，此处按相同固定容量比较。栈会受线程保留容量约束，循环中的分配不会隐式改用堆。原始输出在忽略目录，Git 只保留输入、可复用脚本和文档。

## 原生时序

timing.py 接收父版 Sharpest、候选 Sharpest 和 Rust 的实际 O2 DLL；先用 study.py 为父版／候选分别准备并验证完整输入和堆观察。父版编译器应在独立目录构建，不能覆盖当前测试进程使用的程序集。下列目录均须为本次新建，parent-cli 为已构建父版 CLI 的路径。

```powershell
py -B -X utf8 benchmarks/stackalloc/study.py prepare parent-cli/sharpest.dll artifacts/stackalloc-before
py -B -X utf8 benchmarks/stackalloc/study.py verify artifacts/stackalloc-before
py -B -X utf8 benchmarks/stackalloc/study.py prepare src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll artifacts/stackalloc-after
py -B -X utf8 benchmarks/stackalloc/study.py verify artifacts/stackalloc-after
rustc benchmarks/stackalloc/timing-host.rs --edition=2024 -C opt-level=3 -C panic=abort -C target-cpu=x86-64 -o artifacts/stackalloc-timing-host.exe
py -B -X utf8 benchmarks/stackalloc/timing.py run artifacts/stackalloc-before/sharpest-o2.dll artifacts/stackalloc-after/sharpest-o2.dll artifacts/stackalloc-after/rust_o2.dll artifacts/stackalloc-timing-host.exe artifacts/stackalloc-timing
py -B -X utf8 benchmarks/stackalloc/timing.py verify artifacts/stackalloc-timing
py -B -O -X utf8 benchmarks/stackalloc/timing.py verify artifacts/stackalloc-timing
```

六个任务各采用切片长度 0／17／257，共18项；四个标量栈任务为 target，Pair 栈与显式堆任务为 control。seed 在长度0时为 Int32.MinValue，其他为 Int32.MaxValue。每样本调用 floor(1048576/capacity) 次：普通任务4048次，大缓冲区31次。每次调用均包含完整初始化、切片填充、禁止内联的完整消费及必要释放；切片为空仍须初始化并消费整个缓冲区。

七个独立原生进程、八次预热、十二组配对打乱样本，加载次序轮转；采样期间不要并行构建或测试。计时外将所有实际返回值无损 RLE 保存并由独立整数 oracle 复核；校验实际进程身份、模块／导出地址、无CLR、QPC、顺序和完整文件尾。排除启动、加载、预热、核对和序列化。

每进程取配对对数比中位数，跨进程取几何均值；all／target／control 各等权聚合所属项目。精确枚举1716种七进程 multinomial 组成，权重7^7；每比较按18项加3聚合采用单侧 alpha=0.05/21，不宣称跨比较联合覆盖。固定条件：所有 after/before 单项和聚合上界≤1.03；所有 target after/Rust 单项和 target 聚合上界≤1.10；target after/before 聚合上界<1。其他 Rust 差距也必须报告。完整语言门禁和显式堆控制核验另行满足；时序脚本本身不能替代这两项。

优化前冻结实际源码、编译器、输入、宿主、三个DLL与上述政策。每候选只采一批，不重采、删项或采样后放宽条件。它不覆盖线程栈峰值、进程总内存、GC竞争、编译速度或整个语言。第194轮完整结果和边界见[栈缓冲区完整初始化](../../docs/2026-12-27-栈缓冲区完整初始化.md)。

## 结构体初始化与两个 Rust 对照

reference.rs 保留零值数组再逐项覆盖的写法；reference-from-fn.rs 仅将五条栈初始化改为安全的 array::from_fn，容量、输入检查、切片填充、禁止内联的完整消费及显式堆路径保持。六库校验必须同时覆盖这两个 Rust 版本，不能仅选生成代码较慢的一种报告结果。

timing.py 的默认模式仍以四类标量栈任务为 target。run 增加 --struct-initialization 时，将 Pair 的三个长度设为 target，其余十五项为 control；verify 从冻结计划读取该模式，不需要重复传入开关。原生载体和18项输入格式复用，所有单项仍受父版回退保护。下面的两个输出目录必须为新目录，父版和候选应已用上文命令准备并核验。

```powershell
py -B -X utf8 benchmarks/stackalloc/timing.py run artifacts/stackalloc-before/sharpest-o2.dll artifacts/stackalloc-after/sharpest-o2.dll artifacts/stackalloc-after/rust_o2.dll artifacts/stackalloc-timing-host.exe artifacts/struct-zeroed --struct-initialization
py -B -X utf8 benchmarks/stackalloc/timing.py verify artifacts/struct-zeroed
py -B -O -X utf8 benchmarks/stackalloc/timing.py verify artifacts/struct-zeroed
py -B -X utf8 benchmarks/stackalloc/timing.py run artifacts/stackalloc-before/sharpest-o2.dll artifacts/stackalloc-after/sharpest-o2.dll artifacts/stackalloc-after/rust_from_fn_o2.dll artifacts/stackalloc-timing-host.exe artifacts/struct-from-fn --struct-initialization
py -B -X utf8 benchmarks/stackalloc/timing.py verify artifacts/struct-from-fn
py -B -O -X utf8 benchmarks/stackalloc/timing.py verify artifacts/struct-from-fn
```

结构体初始化候选的固定采用条件要求两个 Rust 对照各一批均满足上述全部时序门槛，同时保持非目标完整IR／有效指令／分支／重定位、实际CSV代码与资源，并通过最终生产完整语言门禁。每比较分别校正，不宣称两批合并的联合覆盖。第195轮未通过 from_fn 对照，生产已恢复；[候选补丁](struct-initialization.patch)仅供后续实验，不参与正常构建。全部失败、原生结果和边界见[双 Rust 初始化对照](../../docs/2026-12-27-双Rust初始化对照.md)。


## Fill 与完整初始化组合

第196轮分别保留只改Fill的真实候选与加入普通值完整初始化证明的组合候选。组合补丁见[struct-buffer-packing.patch](struct-buffer-packing.patch)，是否采用、全部失败和正确性／原生计时证据以[专题记录](../../docs/2026-12-27-结构体缓冲区打包.md)为准。组合验证要求上文两个栈Rust对照，以及[堆填充套件](../span-fill/README.md)的零值覆盖与迭代构造两个Rust对照都通过各自冻结条件；各源码候选、各Rust写法仅一批，不合并候选选择的置信覆盖。源码快照和原始产物仅在独立忽略归档。


## 固定 CPU 的精度模式

`timing.py run` 可追加 `--precise`，须用当前 `timing-host.rs` 重新构建宿主。默认模式保持七进程、十二组样本及原有政策；精度模式固定七进程、八预热、十六组配对打乱样本，测量线程固定逻辑 CPU 2（mask 4），结束后恢复原亲和性。设置失败则保留失败批次并终止，不静默换 CPU。实际元数据及每个样本首尾 CPU 均由 verify 核对。

任务、输入、每样本 Calls、加载轮转、原速度阈值及逐进程重采样方法保持；另要求全部 after/before 单项与聚合的 `upper/lower <= 1.03`。精度不足也阻止采用，不能删样本、追加采样或事后放宽。verify 从冻结计划读取配置，不需要再传开关。默认历史报告可用当前脚本重放，已有冻结批次仍保持原政策。

例如在上文两个结构体时序命令末尾同时追加 `--precise`，分别使用新的输出目录；`--struct-initialization` 仍决定 Pair 是否为目标组。跨栈、堆的普通存储候选还必须满足堆套件及独立完整 CSV 测量条件。当前候选、全部结果和采用决定见[普通结构体存储](../../docs/2026-12-27-普通结构体存储.md)。
