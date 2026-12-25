# 相同进程中的 Sharpest / Rust 调用对照

本工具对上一轮冻结的记录解析 DLL 做三种调用测量：Rust 原生宿主直接通过函数指针调用，以及同一 .NET 宿主的 delegate 和 unmanaged function pointer（calli）调用。原生路径是本批核心成本主报告，另外两种路径用于分析 .NET 采用边界。它们都以 Rust DLL 为语言主对照，不把 .NET 宿主当作 C# 速度竞争实现。

从仓库根目录执行，输出目录须尚不存在：

```powershell
py -X utf8 eng/measure-record-pairs.py artifacts/record-pairs
py -X utf8 eng/analyze-record-pairs.py artifacts/record-pairs --worktree --save
py -X utf8 eng/check-record-pairs.py artifacts/record-pairs --worktree
py -X utf8 -O eng/check-record-pairs.py artifacts/record-pairs --worktree
```

入口要求完整保留父轮 `benchmarks/results/2026-12-25-int32-record-costs-win-x64` 及其引用的记录正确性档案。复用全部十九项输入：六种记录各三档长度与空输入诊断。完整结果仍由四次调用得到，双方全部重扫与输出捕获均计时。每批完整结果数为父轮两倍，短/中/长输入分别 8,192/128/2；空输入为 8,192。

每种宿主各七个独立进程，按轮换顺序执行；每个进程同时加载双方 DLL，加载先后按进程索引交替。每案例每路径预热十次完整结果，再作十二对采样。案例次序与每对内部调用次序使用同一固定 LCG 和 Fisher–Yates 算法，独立验证器重放全部次序。每个进程先取十二对耗时对数比的中位数，再以七个进程为单位精确 bootstrap。三种路径各十九项与一个非空总体，共六十项预先校正。

计时采用 QPC，另保存 GetThreadTimes/GetProcessTimes 的调度 CPU 时间、采样前后的逻辑 CPU 编号，以及 .NET 窗口内托管分配和各代 GC 次数。CPU 计数粒度可能比短批次更粗，零值保留；这些计数包括取样边界开销，不能当作周期精确的热点剖析。读取、固定、加载、校验和文件输出在计时之外。calli 保留正常 GC 转换，没有设置 SuppressGCTransition。

每个进程保存实际加载路径、模块基址、导出地址、测量方法入口、PID/TID、进程创建时间及 QPC 频率。.NET MethodHandle 入口可能是 precode，不能把它直接称为 interop stub 的主体地址；原生方法入口来自实际函数指针。

原始文件为 gzip 压缩的小端二进制，验证器逐个检查全部返回值：

- `SPPAIR01`、UInt32 JSON 头长度、对应 UTF-8 头；
- 每行依次为四个 Int32（案例、样本、路径、实现），三个 Int64（QPC 耗时、线程与进程 CPU 100 ns 单位计数），两个 UInt32（逻辑 CPU 编号），一个 Int64（托管分配），四个 Int32（三代 GC 次数、输出整数数量），随后是全部 Int32 输出；
- `SPEND001`、UInt32 行数、Int64 结束 QPC。原生路径的托管字段使用 -1 表示不适用。

输入 bundle 是十九项原始数据，不将输入编译进内核：Int32 案例数，随后每项为 Int32 字节长度、Int32 完整结果调用数、四个 Int32 预期字段和原始字节。冻结 bundle 可由父轮压缩文件和描述符逐字节重建。

## 单次结果接口与原生内存

宿主追加 `--single-pass` 时加载 `summarize_once`，每次调用将成功标志和三个输出保存到同一四字段结果缓冲区。省略选项保留旧四次接口。头部新增 `Interface=once/legacy`，逐次结果的二进制格式不变；两种模式使用各自的测量循环入口。新版收集入口为：

```powershell
py -X utf8 eng/measure-single-pass-costs.py artifacts/single-pass-costs
py -X utf8 eng/analyze-single-pass-costs.py artifacts/single-pass-costs --worktree --save
py -X utf8 eng/check-single-pass-costs.py artifacts/single-pass-costs --worktree
py -X utf8 -O eng/check-single-pass-costs.py artifacts/single-pass-costs --worktree
```

本入口引用 RFC 0042 的冻结正确性档案，直接复制其中同时包含两个导出的 DLL，不重建解析器。每个接口、每种宿主各七个独立进程；每进程仍同时加载双方实现，十九项输入、批次完整结果数、十次预热和十二对采样保持相同。四种接口/宿主进程组按索引旋转执行，加载顺序交替。两接口的 Sharpest/Rust 结果合计一百二十项校正；每种实现的单次/旧接口结果也按一百二十项单独校正。后者配对的是不同进程的相同索引，不能称为同进程协议比较或编译器优化。

原生宿主另提供 `memory` 命令，入口以七轮轮换顺序各启动空宿主、Sharpest、Rust，仅读取并保持同一份约 15 MiB 输入；两方使用单次接口。五个阶段为 BeforeRead、AfterRead、AfterLoad、AfterWarmup、AfterWork，分别保存工作集、系统峰值工作集、私有提交、系统峰值私有提交。空宿主执行相同的读入和观察但不加载解析器。记录同时关联实际 PID、创建时间、模块与导出地址、预热和执行结果，结束后比对输入字节。计数包含 Rust 宿主、输入、映像和运行库，不能用加载前后的差额推断纯存活堆，也不构成新的 heap-hook 分配观察。
