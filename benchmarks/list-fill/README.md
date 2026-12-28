# 预分配 List 填充与 Rust 主对照

完整任务按批新建指定容量的 List，填入、读取全部元素，再释放。标量 int 与拥有 Leaf 分别对照 Rust Vec<i32> 和 Vec<Box<Leaf>>；拥有工厂禁止内联，避免把分配与释放折叠成纯标量。control 将计算值先放入局部再 Add，作为不满足拟定相邻单语句证明的控制路径。

以下入口要求新目录，不覆盖已有批次：

```powershell
py -B -X utf8 benchmarks/list-fill/probe.py prepare <cli.dll> <new-directory>
py -B -X utf8 benchmarks/list-fill/probe.py verify <directory>
py -B -X utf8 -O benchmarks/list-fill/probe.py verify <directory>
py -B -X utf8 -m unittest discover -s benchmarks/list-fill -p 'test_*.py'
rustc --edition 2024 -C opt-level=3 -C panic=abort benchmarks/list-fill/timing-host.rs -o artifacts/list-fill-host.exe
py -B -X utf8 benchmarks/list-fill/timing.py run <before.dll> <after.dll> <rust.dll> artifacts/list-fill-host.exe <new-timing-directory>
py -B -X utf8 benchmarks/list-fill/timing.py verify <timing-directory>
dotnet restore benchmarks/list-fill/heap-host/Host.csproj --locked-mode
dotnet build benchmarks/list-fill/heap-host/Host.csproj -c Release --no-restore
py -B -X utf8 benchmarks/list-fill/heap.py prepare <probe-directory> <new-heap-directory>
py -B -X utf8 benchmarks/list-fill/heap.py verify <heap-directory>
py -B -X utf8 -O benchmarks/list-fill/heap.py verify <heap-directory>
```

prepare 构建 O0/O2 正常 Sharpest／Rust 和独立 Rust 资源观察版六库，以独立 Python 公式检查完整 i32 结果。冻结源与共享核验函数一并复制，verify 先检查完整清单，再实际加载全部库重跑。资源计数不等于 RSS，正常库与观察库分开。

heap.py 使用独立 .NET 10.0.10 宿主观察四个正常 DLL 的实际 IAT HeapAlloc／HeapFree／HeapReAlloc 请求；每库先执行17B正控制，再检查96个完整任务窗口。检查分配／释放／重分配、累计和峰值请求、峰值存活块数、HeapSize范围、零残留及大小／flags直方图。只替换目标模块的导入槽，不计CLR分配；HeapSize不包含allocator元数据、内部瞬时峰值、栈或RSS。记录路径与本次实际加载路径分别检查，允许复制归档后重放。

## 优化前固定的计时协议

先用同一父版 DLL 的两个独立副本执行唯一一次 A/A 资格批次；第三角色为 Rust。绑定 CPU2，七个独立原生进程、八次预热、十二组样本。32项为四导出 × 宽度0／1／16／256 × seed7／Int32.MinValue，每次四批；调用次数按 timing.py 固定，不能根据正式采样结果调整。每个案例十二组包含六种角色顺序各两次，过程创建、无 CLR、实际加载路径、导出／宿主循环地址、亲和性端点与全部返回值均检查。完整输出在计时后无损 RLE 保存。

按进程取配对 log 比中位数，跨七进程取几何均值。精确枚举1,716种 bootstrap 组成、总权重7^7；每个比较家族32项和all／target／control三个等权聚合，上下界各取单侧 alpha=0.05/35，不声称三个家族联合覆盖。

A/A 要求32项和三个聚合的 after/before 区间全部位于 [1/1.03,1.03]，每个窗口至少5ms。资格失败即阻止候选时序与采用，不重采到通过。

取得资格后才实施和验证候选，再在所有构建与完整语言门禁结束后执行唯一候选批次：after/before 各项及聚合上界≤1.03，非空目标聚合上界<1；after/Rust 几何均值上界≤1.10，单项上界>1.25完整报告；窗口至少5ms。原有语义、借用、初始化、请求资源和完整语言门禁也必须通过。control 的父版／候选实际代码需保持，变化则重新审查控制条件，不豁免控制失败。

这些入口不宣称完整语言速度、GC补充比较、RSS、编译速度或完整部署体积已经达标。模型与反汇编用于解释成本，采用须按预定条件判断。

第236轮的A/A资格失败、实际堆请求、Rust机器码差距和完整回归见[预分配集合填充校准](../../docs/2026-12-28-预分配集合填充校准.md)。历史原始产物保存在本机忽略目录；复核旧批次须先恢复独立归档。

独立的固定32块交错、镜像顺序、缓冲区轮换和严格资格入口见[分块协议](INTERLEAVED.md)。该执行方式保留旧失败，不能替代旧长窗口结果。

晚期可空释放展开后的控制流清理使用独立的[实验协议](LATE-DROP.md)；保留所有原判据并增加完整空输入聚合，旧失败不改判。
