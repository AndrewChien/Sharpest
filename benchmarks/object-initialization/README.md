# 完整对象初始化的 Rust 主对照

比较完整 class 初始化时保留预先清零的父版、跳过清零的候选和 Rust Box。本轮候选已拒绝；生产后端保留父版。以下 flags0 复核及计时需先在独立源码树应用本目录候选补丁；不能将当前生产CLI当作该候选。复用 `output-declarations` 的五个 C ABI 任务，两个拥有工厂分别保持 NoInlining／inline(never)，三个标量任务作为控制。拥有任务保留每次4 B分配和释放，避免把对象工作折叠成单个标量。

先在独立源码树构建父版与候选 CLI，并完成全量语言门禁。以下所有输出目录都应为新目录；不要覆盖旧批次。父版使用仍包含 `--class-flags` 选项的候选复核器，以明确区分其 class flags8 与候选／Rust flags0：

```powershell
py -B -X utf8 benchmarks/output-declarations/study.py prepare <parent-cli.dll> artifacts/object-init-before
py -B -X utf8 benchmarks/output-declarations/study.py prepare <candidate-cli.dll> artifacts/object-init-after
py -B -X utf8 benchmarks/output-declarations/study.py verify --class-flags 8 artifacts/object-init-before
py -B -X utf8 benchmarks/output-declarations/study.py verify artifacts/object-init-after
py -O -B -X utf8 benchmarks/output-declarations/study.py verify artifacts/object-init-after
rustc --edition 2024 -C opt-level=3 -C panic=abort benchmarks/owned-output-return/timing-host.rs -o artifacts/object-init-host.exe
```

准备过程核对 Sharpest／Rust 各 O0／O2 的完整返回值、重新调用结果和模块 IAT 的17 B分配／释放正校准。标量零请求；拥有任务一次4 B且全部释放。它只观察目标模块的 HeapAlloc／HeapFree，不涵盖进程总内存或完整分配器元数据。泛型记录与实例泛型方法另用各自的既有探针检查完整初始化对象的请求标志。

完成构建、语义和资源检查后，冻结源码、实际 DLL／宿主指纹和采用政策，再顺序执行唯一正式独立调用批次与 CSV 批次。独立调用使用原有原生宿主及复核器：

```powershell
py -B -X utf8 benchmarks/owned-output-return/timing.py run artifacts/object-init-before/sharpest-o2.dll artifacts/object-init-after/sharpest-o2.dll artifacts/object-init-after/rust_o2.dll artifacts/object-init-host.exe artifacts/object-init-timing
py -B -X utf8 benchmarks/owned-output-return/timing.py verify artifacts/object-init-timing
py -O -B -X utf8 benchmarks/owned-output-return/timing.py verify artifacts/object-init-timing
```

计时为七个独立原生进程、八次预热、十二组样本、每样本1,048,576次完整调用。实际返回值先写入输出缓冲区，计时后再无损 RLE；核对每次调用的值以及 PID、无 CLR、模块／导出／宿主循环地址、样本顺序和时钟。

20项及all／target／control三个聚合，每比较家族各自按23项校正；按进程取配对 log 比中位数，跨七进程取几何均值。精确枚举1,716种加权 bootstrap 组成，总权重7^7，单侧 alpha=0.05/23。候选／父版全部上界≤1.03，候选／Rust全部上界≤1.10，拥有 target 的候选／父版上界还须<1。

完整 CSV 复用 `benchmarks/csv-row-scan/recheck.py prepare/measure/verify`，两个 CLI、新建输出目录和原始 C# oracle 重新准备；不能使用历史缓存替代。保留28项及main24／borrow12／owned12三个聚合、七进程×两比较、十二组样本及既有 Rust1.10／父版1.03上界条件。独立调用与 CSV 都只采一批，不因同代码控制波动而豁免失败。

普通／`-O`报告须相同。代码节、符号区间和标志变化用于解释成本，不能代替时序，也不能把 CSV 原有的 Rust 优势归给本轮。采用决定、全表、失败和本机归档见[验证记录](../../docs/2026-12-27-对象完整初始化.md)；原始二进制、日志、源码快照和采样只保存在忽略目录。本实验不验收完整语言性能、GC竞争、总进程内存或编译速度。
