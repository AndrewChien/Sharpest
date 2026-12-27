# 拥有型输出的内部值返回实验

本实验以 Rust 为主对照，检查把单个拥有型 `out` 参数改成内部原生返回值，能否消除调用者的输出槽并改善实际耗时。源码任务和正确性／资源检查复用 [输出声明探针](../output-declarations/README.md)，完整调用回退保护复用 [CSV 重验脚本](../csv-row-scan/recheck.py)。本轮结论、全部失败及采用决定见 [专题记录](../../docs/2026-12-27-拥有输出值返回.md)。

候选只处理返回 `void`、恰有一个输出且该输出为非 Copy、非借用句柄的内部函数；大于 8 B 的 variant 仍间接传递。调用处仍按原顺序求值实参，并在原位置释放／清空旧拥有值；被调用者使用局部输出槽，正常返回后由调用者接收值。不改变源码的确定赋值、所有权、再次赋值清理或外国 ABI。多输出、有源码返回值与 Copy 输出保留原约定。该变换依赖现有独占、不能逃逸的输出位置契约；将来开放地址观察、用户析构或栈展开时需要重新检查。

先从所需的确切源码分别构建父版／候选 CLI，保留源码与实际工具链身份；不得用当前生产 CLI 冒充实验候选。Windows x64 下从根目录执行，所有输出目录必须全新：

```powershell
py -B -X utf8 benchmarks/output-declarations/study.py prepare <父版CLI>/sharpest.dll artifacts/owned-output-before
py -B -X utf8 benchmarks/output-declarations/study.py prepare <候选CLI>/sharpest.dll artifacts/owned-output-after
py -B -X utf8 benchmarks/csv-row-scan/recheck.py prepare <父版CLI>/sharpest.dll <候选CLI>/sharpest.dll artifacts/owned-output-csv
rustc --edition 2024 -C opt-level=3 -C panic=abort benchmarks/owned-output-return/timing-host.rs -o artifacts/owned-output-host.exe
```

CSV oracle 宿主引用测试工程，应先准备，再运行完整语言门禁，避免 Windows 测试程序集文件锁。准备保留 O0／O2 的完整返回值、实际请求校准、IR、对象及反汇编。Sharpest 采用仓库锁定 LLVM 的 O2，Rust 工作负载采用 opt-level=2、panic=abort、单代码生成单元、通用 x86-64；宿主自身的 O3 是所有比较共用的测量循环，不改变库的优化级别。

语言门禁及所有其他构建／测试结束后，顺序执行一次正式独立调用批和一次 CSV 批，不并行采样：

```powershell
py -B -X utf8 benchmarks/owned-output-return/timing.py run artifacts/owned-output-before/sharpest-o2.dll artifacts/owned-output-after/sharpest-o2.dll artifacts/owned-output-after/rust_o2.dll artifacts/owned-output-host.exe artifacts/owned-output-timing
py -B -X utf8 benchmarks/csv-row-scan/recheck.py measure artifacts/owned-output-csv
py -B -X utf8 benchmarks/owned-output-return/timing.py verify artifacts/owned-output-timing
py -O -B -X utf8 benchmarks/owned-output-return/timing.py verify artifacts/owned-output-timing
py -B -X utf8 benchmarks/csv-row-scan/recheck.py verify artifacts/owned-output-csv
py -O -B -X utf8 benchmarks/csv-row-scan/recheck.py verify artifacts/owned-output-csv
```

独立调用矩阵是五个 `(int a, int b, int flag) -> int` 导出 `inferred`／`typed`／`discard`／`owned`／`owned_discard`，各取 `(7,3)` 和 `(Int32.MinValue,Int32.MaxValue)`、flag 0／1，共 20 项。前三类是标量控制，后两类是 8 项拥有目标；拥有构造禁止内联。每个样本调用 1,048,576 次，包含任务、原生调用和结果存储，排除启动、加载、八次预热、核验和序列化。

七个独立原生进程各执行十二组配对打乱样本，轮换三库加载顺序。每次计时都写入全部实际返回值，在计时结束后无损游程编码；重放验证每个游程的值、正长度、完整总数和规范相邻边界。不是只保存折叠值或首尾结果。另核对 PID／创建时间、无 CLR、真实模块／导出／宿主循环地址、QPC、CPU 时间及样本顺序。

按进程取十二组配对 log 耗时比的中位数，再对七进程取几何均值。枚举 1,716 种加权 bootstrap 组成，总权重为 `7^7`；20 项加 all／target／control 三聚合，各比较家族分别用单侧 alpha=`0.05/23`，不宣称多个比较的联合覆盖。聚合在自己的案例内等权。

采样前固定采用条件：每个候选／父版项目及聚合上界 ≤1.03，每个候选／Rust 项目及聚合上界 ≤1.10，拥有 target 的候选／父版聚合上界 <1，完整 CSV 的既有 28 项加三个聚合保护、请求模型及完整语言门禁也须通过。只采一批，不为通过而重采、删项或放宽门槛。`verify` 退出成功只表示证据完整；实际是否达标必须读取 `acceptance_failures`。

函数对象区间可能包含对齐，不能由代码长度推导提速；目标模块堆请求也不等于进程总内存。此实验不提供 GC 竞争、编译速度或整个语言已达到 Rust 的结论。原始产物、日志、采样、源码快照和指纹只留在忽略目录。
