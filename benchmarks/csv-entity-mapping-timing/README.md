# CSV 缓冲区的独立进程计时

沿用[实体映射探针](../csv-entity-mapping/README.md)的 `buffer`／`direct_buffer`，在同一批次比较父版 Sharpest、候选 Sharpest 和 Rust。先完成各自产物的完整值与堆验证，再运行计时；采样期间保持项目构建与回归测试停止。原生产物从给定路径复制进全新输出目录，不依赖历史归档。

```powershell
dotnet restore benchmarks/csv-entity-mapping-timing/Host.csproj --locked-mode
dotnet build benchmarks/csv-entity-mapping-timing/Host.csproj -c Release --no-restore
py -X utf8 benchmarks/csv-entity-mapping-timing/measure.py run <parent.dll> <candidate.dll> <rust.dll> artifacts/csv-timing-new
py -X utf8 benchmarks/csv-entity-mapping-timing/measure.py verify artifacts/csv-timing-new
py -X utf8 -O benchmarks/csv-entity-mapping-timing/measure.py verify artifacts/csv-timing-new
```

三份 DLL 必须导出相同 C ABI 的上述两个入口。父版的完整值／堆结果使用对应版本的校验器，避免把旧flags8产物交给要求新flags0的校验器。宿主固定 .NET 10.0.10，采样器为每个宿主设置`DOTNET_TieredCompilation=0`、`DOTNET_TieredPGO=0`、`DOTNET_ReadyToRun=0`，并核对进程回报的实际环境配置。每种实现各七个独立进程，共七组三元组；三种实现的六种排列各执行一次，再执行一次固定排列。每进程覆盖八种长度（0／1／7／9／10／17／257／4096）、两种字段顺序和两条路径。每项八批预热、十二批计时，每批100,000次调用。所有806,400,000个计时输出保存在压缩二进制记录中，校验器逐项核对；时钟包含原生分配、FFI与结果写入，排除启动、加载、预热、检查和压缩。

方案在启动第一个进程前落盘，固定实际 DLL／宿主摘要、顺序、案例、统计方法和本实验验收条件。进程内取批中位数，以七组三元组为单位计算成对几何耗时比；精确枚举1716种经验 bootstrap 计数向量，权重总和为7^7。每条路径的 candidate/Rust、candidate/parent、parent/Rust 各有独立17项家族（16案例和总体），上下界各用单侧 alpha=0.05/17；不声称这些家族合起来具有95%覆盖率。

本入口固定的候选条件为：两条路径各自对父版总体和两个4096案例的校正上界小于1，所有案例对父版上界不超过1.03，对Rust每案例和总体上界不超过1.10。`acceptance_failures`保留每项失败，运行成功本身不表示达标。1.03是本实验允许的逐项回退上限，1.10是本批Rust距离门槛；均不替代语言整体性能验收。只覆盖Copy实体缓冲区任务，不覆盖拥有实体、进程总内存、GC速度和构建速度。

`verify`只读输入，重新核对实际文件摘要、21个唯一PID、运行时／采样形状、完整输出、顺序和统计结果。复制输出目录时应保留`inputs`、`plan.json`、`launches.json`及所有进程JSON／压缩记录。正式冻结还应另外保存源码、构建工具链、完整门禁及实际反汇编。所有过程和二进制结果留在Git之外。
