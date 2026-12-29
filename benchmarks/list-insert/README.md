# 有序插入完整任务探针

Rust `Vec::insert` 为主对照。四个导出分别覆盖标量／拥有叶对象，以及预留一槽／精确满容量后增长；每个任务均构造原前缀、插入一项、消费长度和全部有序元素，再清理集合。具名 Sharpest 调用按源码先求值 item、再求值 index。独立 Python oracle 通过列表拼接计算完整有符号 i32 返回值，不依赖进程退出码的低字节。

```powershell
py -B -X utf8 benchmarks/list-insert/probe.py prepare src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll benchmarks/results/list-insert-new
py -B -X utf8 benchmarks/list-insert/probe.py verify benchmarks/results/list-insert-new
Push-Location benchmarks/list-insert
py -B -X utf8 -m unittest test_probe.py
py -B -O -X utf8 -m unittest test_probe.py
Pop-Location
```

prepare 创建新目录，冻结源码、工具／编译器指纹、实际命令、O0/O2 DLL、IR、对象文件和反汇编；verify 先核对清单，再实际加载 DLL 重放所有返回值与 Rust 资源窗口。它依赖相邻 `named-arguments/probe.py` 的通用命令、PE 和清单工具，冻结后保存为 shared.py，独立归档无需查找旧批次。

正常 Rust／Sharpest 机器码和带 allocator 观察的 Rust 构建分开。观察构建使用指针 black_box，保证资源请求可见，按构造后／插入后／最终三个阶段核对成功分配数、重分配数、释放数、初始请求字节、重分配请求字节、存活请求字节和峰值请求字节。Sharpest 原生资源路径由 `ListInsertTests.ResourceTraces` 的手写事件与强制搬迁测试独立覆盖；此探针不声称已在 DLL 上观察 Sharpest 请求。

容量增长差异保留：当前 Sharpest 由 0 起步到4，其后翻倍；Rust 对这些元素采用至少4项的非零容量，因此从精确容量1增长时 Rust 到4、Sharpest 到2。资源 oracle 不强迫二者容量相同。所有数字仅表示请求负载，排除 allocator 元数据、重分配临时双缓冲、栈与进程内存。

上述 probe.py 不计时，不把指令数、产物大小或资源请求当作吞吐／RSS 达标证明。IR 与实际 PE 反汇编用于检查边界分支、可选增长、后缀搬移、有效长度更新及最终清理；发现与 Rust 的差距应保留并分轮优化。

## 稳态时序与同二进制控制

`study.py`／`timing-host.rs` 使用正常 O2 库，Rust 为主对照，同一 Sharpest DLL 两个字节相同副本为同时 A/A 控制。四导出各8种输入，共32项；28个初始非空插入为 core，4个初始空集合为 control，all 保留全部。每次完整调用包括构造、插入、消费长度及全部有序元素、最终清理；预留和触发增长均包含在核心中。

```powershell
rustc benchmarks/list-insert/timing-host.rs --edition=2024 --target=x86_64-pc-windows-msvc -C opt-level=2 -C panic=abort -C codegen-units=1 -C target-cpu=x86-64 -o artifacts/list-insert-timing.exe
py -B -X utf8 benchmarks/list-insert/study.py smoke benchmarks/results/list-insert-new/release/sharpest.dll benchmarks/results/list-insert-new/release/rust.dll artifacts/list-insert-timing.exe benchmarks/results/list-insert-smoke
py -B -X utf8 benchmarks/list-insert/study.py verify benchmarks/results/list-insert-smoke
py -B -X utf8 benchmarks/list-insert/study.py run benchmarks/results/list-insert-new/release/sharpest.dll benchmarks/results/list-insert-new/release/rust.dll artifacts/list-insert-timing.exe benchmarks/results/list-insert-timing
py -B -X utf8 benchmarks/list-insert/study.py verify benchmarks/results/list-insert-timing
```

输出目录必须为新目录。先完成源码／正常库构建、值检查与 smoke，再开始正式采样，采样时不并行构建或运行其他基准。smoke 永远无资格；正式采样前冻结预算和判定，正式不筛样本或重采以通过门槛。宿主固定CPU2，7独立进程，各8预热／12样本，每角色32片，16个角色排列及反序镜像交错，输出缓冲区轮转、填毒，全部i32值组后验证并无损记录。最大每缓冲区1MiB、共3MiB，属于宿主输出存储。

主时间为每角色32片QPC服务区间之和，包括调用和结果存储，排除片间间隙、加载、预热、验证及序列化；它不是独占长窗口或进程总时长。每进程取12组配对log比中位数，再跨7进程几何平均。每家族32项＋3聚合，上下界各采用单侧alpha=0.05/35，精确枚举1,716个多项组成、总权重823,543；不同家族不声称联合覆盖。

A/A所有32项及3聚合界须位于[1/1.03,1.03]，且每逻辑服务样本至少5ms，方可解释预定性能门槛：核心 Sharpest/Rust 上界≤1.10，并逐项公开上界>1.25的任务。无资格时仍报告全部分布，但不写成通过性能验收。该协议不用于编译器候选采用，不代表整体语言、RSS或GC结论。

校验器冻结源码和策略，核对实际PID／创建时间、加载路径／基址／导出地址、宿主循环地址、CPU端点、QPC、完整片段次序、返回值及尾标记。依赖的通用PE和精确权重工具随source目录冻结，历史回放不依赖旧工作区。

本机批次与全部结果见[有序插入稳态时序](../../docs/2026-12-29-集合有序插入稳态时序.md)，包括未通过A/A资格的正式批次；不把该批的描述比值写成性能通过。
