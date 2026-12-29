# 连续区间删除的完整任务

Rust `Vec::drain` 为主对照；额外保留相同任务逐次 RemoveAt／Vec::remove 的路径。每个调用构造固定容量集合，消费全部被删元素，删除连续范围，消费结果长度及全部幸存元素，最后释放集合。scalar 为 int／i32，owned 为唯一 Leaf／Box<Leaf>。输出为完整 i32 折叠值，独立 Python 列表模型给出预期；原生值比较与逐元素 C#／HIR 差分相互补充。

```powershell
dotnet build Sharpest.sln -c Release --no-restore -t:Rebuild
py -B -X utf8 benchmarks/list-remove-range/test_probe.py
py -B -O -X utf8 benchmarks/list-remove-range/test_probe.py
py -B -X utf8 benchmarks/list-remove-range/probe.py prepare src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll artifacts/list-remove-range
py -B -X utf8 benchmarks/list-remove-range/probe.py verify artifacts/list-remove-range
py -B -O -X utf8 artifacts/list-remove-range/source/probe.py verify artifacts/list-remove-range
```

width 限0..256，index 限0..width，count 限0..width-index，包含负数、极值、全部／零长／前中后范围及固定随机输入。非法原始 RemoveRange 范围由语言测试独立核对 panic70；这里的限幅只定义基准输入，不改变语言规则。

O0/O2 各构建正常 Sharpest、正常 Rust、独立 Rust 观察版。观察版通过 GlobalAlloc 包装 System，以限定 black_box 保留集合／Box 实际地址，单独记录删除前、删除后和任务结束的分配／重分配／释放次数、累计请求、当前存活与峰值 payload；它不替代正常优化库。Sharpest 实际释放次序由四配置手写资源轨迹检查。备用区不清零，删除不分配或缩容。

保存完整输入、CLI／工具指纹、真实命令及退出状态、实际 DLL／对象／IR／反汇编和 PE 信息。双方固定 Windows x64、x86-64 基线、O0/O2；Rust panic=abort、单 codegen-unit。verify 核对冻结字节并新鲜加载六个真实库、逐次检查所有完整返回值与 Rust 请求阶段；它会执行原生代码，但不采样时间／RSS。历史重放先恢复独立归档并使用冻结校验器，普通构建不依赖历史产物。

单次后缀搬移、请求 payload、机器码长度、实际时间、存活堆和进程内存分别解释；本探针没有吞吐或 RSS 采用门槛，不能用操作结构推断总体 Rust 级性能或快于 GC。

## 稳态时序与同二进制控制

`study.py` 使用正常 O2 库，另加载同一 Sharpest DLL 的两个逐字节相同副本作为 A/A 控制，Rust 为主对照。四导出各有8种范围，共32项：空集合、单元素保留／删除、16项集合的前／中／后段、256项集合的中段／全删。固定seed7、调用预算和所有完整i32输出；原始值与非法范围仍由上述差分／panic测试覆盖。

```powershell
py -B -X utf8 benchmarks/list-remove-range/test_study.py
py -B -O -X utf8 benchmarks/list-remove-range/test_study.py
rustc benchmarks/list-remove-range/timing-host.rs --edition=2024 --target=x86_64-pc-windows-msvc -C opt-level=2 -C panic=abort -C codegen-units=1 -C target-cpu=x86-64 -o artifacts/list-remove-range/timing-host.exe
py -B -X utf8 benchmarks/list-remove-range/study.py smoke artifacts/list-remove-range/release/sharpest.dll artifacts/list-remove-range/release/rust.dll artifacts/list-remove-range/timing-host.exe artifacts/list-remove-range-smoke
py -B -X utf8 benchmarks/list-remove-range/study.py run artifacts/list-remove-range/release/sharpest.dll artifacts/list-remove-range/release/rust.dll artifacts/list-remove-range/timing-host.exe artifacts/list-remove-range-formal
py -B -X utf8 benchmarks/list-remove-range/study.py verify artifacts/list-remove-range-formal
py -B -O -X utf8 artifacts/list-remove-range-formal/source/benchmarks/list-remove-range/study.py verify artifacts/list-remove-range-formal
```

正式批次固定7个独立原生进程、CPU2、8次预热、12组样本。每组将调用拆成32片，16个角色排列及其镜像交错，三个输出缓冲区按角色／样本／案例／进程轮转，计时前填毒；全部实际返回值计时内写出、组后检查并无损RLE保存。记录真实加载路径／基址／导出地址、PID／创建时间、宿主循环地址、CPU端点、QPC、组跨度及片间空隙，不过滤样本或减计时器成本。

调用预算在正式批次前固定：宽度0各4,194,304次；宽度1标量／拥有为262,144／131,072次；宽度16为262,144／16,384次；宽度256为32,768／2,048次。区间／逐项版本使用相同预算。smoke用于检查宿主及事先校准窗口，不能混入正式统计；正式运行后不调整预算以求通过。

主时间为每角色32片QPC服务时间之和，不包含片间空隙，不能当作独占长窗口或整个三角色组的墙钟吞吐。进程内12个配对log比取中位数，跨7进程几何平均；精确枚举1,716个多项组成、总权重7^7。每比较家族32项及all／core／control三个等权聚合，上下界各用单侧alpha=0.05/35，比较家族之间不声称联合覆盖。core只包含真正删除非空范围的两个区间导出，逐项删除和零删除案例继续完整报告。

同一正式批次的A/A控制要求全部35项区间位于[1/1.03,1.03]，且每逻辑服务窗口至少5ms；不通过时Rust比值仅作诊断，不重新采样求通过。通过后本批核心Sharpest/Rust几何均值上界须≤1.10，逐项上界>1.25全部列出。smoke永不具备资格。本协议不采用编译器优化候选，不包含RSS、GC、构建速度或完整语言验收结论。

历史只读复核先恢复独立归档，使用其中冻结的study.py及完整source目录；新构建不依赖历史归档。

## 正常库堆请求

`heap.py` 使用未加入观察代码的正常O0/O2 Sharpest及Rust库，复用共享IAT观察器。每库832个任务窗口，覆盖两个删除算法、标量／拥有对象、范围边界／极值及两个seed；每项无观察／带观察完整i32结果均对独立模型检查。每库另有17B分配释放及17→33B重分配释放正控制。核对实际加载路径、DLL指纹、导出RVA、分配／释放／重分配计数、请求直方图、峰值存活请求／块数、HeapSize与最终零残留。

```powershell
py -B -X utf8 benchmarks/list-remove-range/test_heap.py
py -B -O -X utf8 benchmarks/list-remove-range/test_heap.py
# 先按上文从当前源码执行 probe.py prepare，再使用其新建目录：
py -B -X utf8 benchmarks/list-remove-range/heap.py prepare artifacts/list-remove-range artifacts/list-remove-range-heap
py -B -X utf8 benchmarks/list-remove-range/heap.py verify artifacts/list-remove-range-heap
py -B -O -X utf8 artifacts/list-remove-range-heap/source/benchmarks/list-remove-range/heap.py verify artifacts/list-remove-range-heap
```

prepare按锁文件构建.NET10.0.10宿主，保存真实构建命令／退出状态、四个正常库及可迁移冻结校验器；verify执行四个新鲜宿主进程。历史回放使用恢复的独立归档与冻结source，普通构建不依赖旧批次。

只观察目标DLL的HeapAlloc／HeapFree／HeapReAlloc及HeapSize存活区间，CLR观察器的分配不计。它不测时间，也不包含分配器元数据／内部瞬时峰值、栈、RSS或进程私有提交。完整任务总计数不能单独确定删除瞬间的释放阶段；此前阶段探针与资源轨迹继续分别解释。Sharpest叶对象分配flags=8，Rust为0，字节相同不表示初始化成本相同。实际批次、全部边界及继承范围见[正常库堆请求验证](../../docs/2026-12-29-集合区间删除正常堆请求.md)。

## 独立原生进程内存

`memory.py`与`memory-host.rs`覆盖上述32种时序任务，每任务／角色7个独立原生进程，共672个；同一Rust宿主承载Sharpest／Rust／不加载DLL的空载对照。每进程8次预热、32次完整调用及40个结果槽，只保留当前任务的32B输入文件和28B标量参数字段。逐个检查完整返回值／空载哨兵、输入不变、无CLR、真实加载地址和卸载。原时序Calls仅作元数据，不执行其预算。

```powershell
py -B -X utf8 benchmarks/list-remove-range/test_memory.py
py -B -O -X utf8 benchmarks/list-remove-range/test_memory.py
# 先按上文从当前源码执行 probe.py prepare：
py -B -X utf8 benchmarks/list-remove-range/memory.py prepare artifacts/list-remove-range artifacts/list-remove-range-memory-prepared
py -B -X utf8 benchmarks/list-remove-range/memory.py run artifacts/list-remove-range-memory-prepared artifacts/list-remove-range-memory
py -B -X utf8 benchmarks/list-remove-range/memory.py verify artifacts/list-remove-range-memory
py -B -O -X utf8 artifacts/list-remove-range-memory/prepared/source/benchmarks/list-remove-range/memory.py verify artifacts/list-remove-range-memory
```

prepare构建原生宿主并运行7项测试（含独立16MiB提交／触页／释放校准）及双方实际错误返回值控制；run复制冻结准备包，按六种角色排列轮换顺序观察唯一正式批次。新目录只用一次，所有失败与原值保留。开始前后观测构建工具，非节点或CPU增长的节点均拒绝；不停止外部进程。verify只读校验，不执行DLL或重新采样；实际原生值重放使用probe.py verify。历史复核先恢复独立归档，使用冻结source。

保留BeforeRead、AfterRead、AfterLoad、AfterWarmup、AfterWork、AfterUnload六阶段的工作集、私有提交、生命周期工作集／提交峰值和累计页错误；QPC包围API读取，序列化及报告写入在最后快照之后。峰值包含启动／加载／预热／卸载，非工作阶段独立峰值或包含报告I/O的最终进程峰值。逐项保存七值、min／median／max、有符号Sharpest−Rust差额及空载，不跨进程减空载构造纯库成本。没有吞吐、GC、分配器存活堆或总体内存达标结论，结果与不利项见[进程内存验证](../../docs/2026-12-29-集合区间删除进程内存.md)。
