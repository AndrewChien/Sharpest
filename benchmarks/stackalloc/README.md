# stackalloc 与 Rust 固定栈数组

主对照为 Rust。五条栈路径使用相同容量和元素布局：int／byte／char／Pair 各 259 个元素，大 int 缓冲区 32,769 个元素。两侧先做相同的显式输入检查，完整初始化每个元素、填充内部长度为 0–257 的切片，再由不内联函数消费整个缓冲区并返回完整 int32。显式堆控制采用同容量的 259 个 int；不把 API 增加或代码区间变短视为提速证明。

```powershell
dotnet build Sharpest.sln -c Release --no-restore
py -B -X utf8 benchmarks/stackalloc/study.py prepare src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll artifacts/stackalloc-study
py -B -X utf8 benchmarks/stackalloc/study.py verify artifacts/stackalloc-study
py -B -O -X utf8 benchmarks/stackalloc/study.py verify artifacts/stackalloc-study
```

prepare 必须使用新的输出目录。它保存源码、实际编译器、工具版本、四个 O0／O2 原生库、COFF／反汇编、完整返回值、实际模块堆请求和 17 B IAT 校准。观察器用 .NET 10.0.10 宿主调用同一 C ABI，Rust 才是被比较实现；宿主启动不计入模块堆请求。verify 用独立整数 oracle 检查全部结果，重新调用全部输入并核对冻结指纹与资源计数。运行不依赖历史归档。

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
