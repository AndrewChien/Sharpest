# 序列扫描：独立原生逐次／批量对照

Rust 是主对照。复用 `../sequence-loop-bounds/Kernels.sp` 与 `reference.rs` 的六个完整数组／Span 扫描，不修改旧源码。新增普通 `.sp` 批量方法，逐项调用旧内核并写入宿主 `Span<int>`；Rust 使用同样的循环。保留原 scalar 导出，分别测量原生宿主逐次间接调用及一次进入批量函数两条路径。双方均允许正常内联、常量传播和分配优化；两条路径的差额包含这些因素，不能解释为纯 CLR 转换成本。

准备与验证（仓库根目录，Windows x64）：

```powershell
dotnet build src/Sharpest.Cli -c Release --no-restore
py -3 -X utf8 benchmarks/sequence-batches/test_protocol.py
py -3 -X utf8 -O benchmarks/sequence-batches/test_protocol.py
py -3 -X utf8 benchmarks/sequence-batches/study.py prepare src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll artifacts/round268/prepared-01
py -3 -X utf8 benchmarks/sequence-batches/study.py verify artifacts/round268/prepared-01
py -3 -X utf8 benchmarks/sequence-batches/timing.py run artifacts/round268/prepared-01 artifacts/round268/timing-01
py -3 -X utf8 benchmarks/sequence-batches/timing.py verify artifacts/round268/timing-01
```

目录必须新建。准备包冻结 CLI 完整输出、实现源码、原输入、所有宿主源码与依赖、命令及版本。Sharpest 与 Rust 编译单元显式使用 `x86-64` 及相同有效特性；Rust 保留同次构建的优化前后 bitcode、公开 IR、对象、汇编与实际 DLL。预编译 Rust 标准库不是这些特性检查覆盖的源码编译单元。

四个 O0/O2 库各验证 36 项 × `[0,1,7,64]` 次调用 × 两条路径的完整整数输出及两端各四个哨兵，使用固定 .NET 10.0.10 外部宿主观察目标模块自身 IAT 堆请求，另做真实 17B 分配／释放正控制。逐次非空调用要求每次一个数组；批量路径允许优化减少分配，但必须保留实际计数、请求尺寸、标志及峰值。此资源范围不包含宿主分配、栈、分配器元数据和进程内存；该托管宿主不用于计时。

计时使用 Rust 独立原生宿主，记录真实进程创建身份、加载路径、基址、12 个导出地址、两个宿主循环地址、输出地址、QPC 及线程／进程 CPU 时间。设置并恢复线程亲和到 mask=4，验证窗口起止 CPU 为 2，检查 CLR 未加载。正式运行之前，七个调度索引各做无预热、128 次调用、两镜像样本的完整正控制；另实际启动一次错误预期负控制。正确性预检允许短于 QPC 分辨率的零计时，不能参与性能统计；正式样本必须为正计时且接受 1ms 资格门槛。输入与 DLL 的调用前后指纹必须相同。

固定协议在 `timing.py:policy()`：

- 全部六种扫描 × 长度 `0,1,7,17,257,4096`，种子为偶数长度 `int.MinValue`、奇数长度 `int.MaxValue`。长度零每窗 `16,777,208` 次，其他长度 `min(262144,max(256,8388608//length))` 次。输出含八个哨兵的最大缓冲区恰为 64MiB，无自适应预算。
- 四角色为 Sharpest A/B、Rust A/B，A/B 是两个文件名下字节相同的完整 DLL。每角色都有 scalar/batch 两种路径。每进程两次预热／12 样本，七个独立进程；每案例两路径各自的角色位置和有向邻接精确平衡，路径次序也镜像。
- 每窗检查并保留全部实际整数结果的无损 RLE 与八个哨兵。窗口包含调用、目标分配、初始化、扫描、释放和输出写入；缓冲区重置、验证、RLE 和 I/O 在窗外。空输入批量路径可能折叠为快速填充，仍须保留并接受相同的资格检查。
- 每个进程先取六对镜像 log 比值的中位数，再对七进程取几何均值；总体对 36 项等权。七进程为重采样单位，精确 1,716 个多项组合、权重总数 `7^7`。八比较 × 37 终点，每侧尾概率 `.05/(2*37*8)`；这是名义 bootstrap 多重比较分配，不是精确覆盖保证。
- 四个 A/A 比较族的全部区间须在 `[1/1.03,1.03]`，全部计时窗口须 ≥1ms。固定一次正式批次，资格失败仍完整披露，不能重采到通过。通过资格后，两条路径各自 Sharpest/Rust 总体上界 ≤1.10 才能标记本范围探索门槛通过；单项上界 >1.25 全部披露。

没有生产优化候选。`performance_acceptance` 固定为 false；本实验不新增 GC 比较、全进程内存或完整语言验收。所有原始证据仅在本机忽略目录，源脚本和结果总结入库；历史回放需恢复独立归档，普通源码验证不依赖历史产物。
