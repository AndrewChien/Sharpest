# 标量序列扫描与 Rust 对照

本目录验证 [RFC 0082](../../docs/rfcs/0082-sequence-loop-bounds.md) 的候选优化。六个两参数 C ABI 导出分别扫描正向数组、反向数组、倒数游标数组、反向 Span、倒数游标 Span，以及保留 NoInlining 读取调用的控制路径。每次包含 char／u16 数组分配、完整初始化、消费所有元素的 int32 折叠及释放；两种扫描方向使用各自独立预期值。

本轮未采用从末尾访问的受限证明；普通扫描保留作为控制。覆盖普通扫描的第一版在正式计时前因 CSV O0 代码变化而拒绝并留存，不改变下述采用条件。

`study.py` 生成 340 组长度／seed，核对 Sharpest 与 Rust O0／O2 的完整返回值和校准后的模块 HeapAlloc／HeapFree 请求，保存实际对象、IR 和反汇编。长度覆盖空、单元素、短输入及 65,536 元素。Sharpest 完整写入后的分配 flags 为 0，Rust 初始化 Box 数组 flags 为 8；两者相同的字节请求不能外推为相同进程总内存。

```powershell
dotnet build Sharpest.sln -c Release
py -B -X utf8 benchmarks/sequence-loop-bounds/study.py prepare <before-cli.dll> artifacts/loops-before
py -B -X utf8 benchmarks/sequence-loop-bounds/study.py prepare src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll artifacts/loops-after
py -B -X utf8 benchmarks/sequence-loop-bounds/study.py verify artifacts/loops-before
py -B -O -X utf8 benchmarks/sequence-loop-bounds/study.py verify artifacts/loops-after
rustc --edition=2024 -C opt-level=3 -C panic=abort -C target-cpu=x86-64 benchmarks/sequence-loop-bounds/timing-host.rs -o artifacts/loop-timing-host.exe
py -B -X utf8 benchmarks/sequence-loop-bounds/timing.py run artifacts/loops-before/sharpest-o2.dll artifacts/loops-after/sharpest-o2.dll artifacts/loops-after/rust_o2.dll artifacts/loop-timing-host.exe artifacts/loop-timing
py -B -X utf8 benchmarks/sequence-loop-bounds/timing.py verify artifacts/loop-timing
py -B -O -X utf8 benchmarks/sequence-loop-bounds/timing.py verify artifacts/loop-timing
```

所有输出目录要求新建。父版 CLI 应独立从指定 Git 源码构建；普通准备和验证不依赖历史结果目录。依赖本机 Windows x64、仓库规定的 .NET／LLVM，以及 Rust／MSVC 工具链。`Host.csproj` 复用仓库内现有堆观察器，Python 复用现有 COFF、PE 与 bootstrap 工具；不下载对照二进制。

## 冻结的时序协议

六个导出各测长度 `0,1,7,17,257,4096`，共 36 项。七个独立原生进程、三库加载顺序轮换、八轮预热、每项十二个打乱顺序的配对样本。每批调用次数为 `clamp(1048576/max(length,1),32,262144)`。实际计时返回流在计时结束后无损 RLE 保存。验证器检查 PID、创建时间、无 CLR、实际导出／宿主循环地址、QPC、调用序列及每个返回值。

进程内取配对 log 比值的中位数，再跨七进程取几何均值；每项及三个聚合使用七进程的 1,716 个精确加权 bootstrap 组合，权重总数为 `7^7`。每个比较族单侧 alpha 为 `0.05/39`，不宣称比较族之间的联合覆盖。

倒数数组、反向 Span、倒数 Span 共 18 项是 target，其余 18 项是 control。采用要求同时满足：

- 候选／父版全部单项及 all／target／control 聚合的耗时比上界 ≤1.03；target 聚合上界 <1。
- 候选／Rust 全部单项上界 ≤1.25，三个聚合上界 ≤1.10。
- 完整语言门禁通过，实际完整 CSV 的父版／候选 O0、O2 `.text` 及堆观察不变。

仅采一批，保留全部失败，不通过重采、删项或放宽阈值采用候选。CSV 使用既有 `benchmarks/csv-row-scan/recheck.py` 另行记录一批；当代码和资源不变时，时序仅作描述，不能将其差额归因于此次优化。其验证器仍如实输出自身旧门槛的失败列表，不隐去这些结果。

验真成功的退出码不表示采用成功，必须检查 `acceptance_failures` 和完整门禁／CSV 范围条件。生成日志、原始返回流、报告及所有二进制只保留在 Git 忽略目录。运行性能结论仅适用于这些完整调用，不覆盖启动、整体语言、进程总内存、GC 或编译速度。

实际采用决定、全部单项与失败见[本轮验证](../../docs/2026-12-27-从末尾扫描边界证明.md)。

如需重建本轮被拒候选，请在独立工作副本应用本目录的 `candidate.patch` 后构建 CLI；`broad-candidate.patch` 是第一版，单独应用，二者互斥。补丁仅保留实验实现，不表示当前生产编译器启用该证明。

## .NET GC 补充诊断

`managed-timing` 在同一 36 项输入上补测 .NET 10.0.10 Release JIT（Tiered PGO）与 NativeAOT。每个进程加载 Sharpest O2 和 Rust O2 DLL，并测六种原有内核、原始 C# 数组分配实现及等价的 `ArrayPool<char>` 实现。托管代码可以直接调用；没有人为添加 C ABI 边界。每种内核只在计时批次开始时分派一次，重复调用循环中没有按内核编号分支。Rust 仍是主要性能与代码生成对照，这组 CLR 进程结果不能替代 `timing.py` 的独立 native Rust 家族。

两个 .NET 载体各使用七个独立进程、每进程八轮预热和十二轮交错样本。输入、返回值和调用数与 native 探针相同。工作进程逐批记录近似托管分配字节（`GetTotalAllocatedBytes(false)`）、自然 GC 次数及暂停时间，另记预热后整个记录阶段的总量，包含该阶段宿主活动；没有调用 `GC.Collect`、进入 `NoGCRegion` 或压制 GC。池化只操作长度内的有效区域，包含租借、初始化、扫描和归还，存储继续由池保留。所有实际返回值先逐个检查，再按相同值的单段保存。

诊断统计在各载体内每案例先取十二个样本耗时的中位数。Rust 比为同一载体内的 Sharpest／Rust；.NET 比在两个载体的原始数组／池化四个选项中选择观测中位耗时最小者，分子取该选项所在载体的 Sharpest 时间。跨载体按进程序号对齐作探索统计；这不是随机配对的时间块，也不等于独立原生 Sharpest 与最快 .NET 的正式比较。七个进程为重采样单位，使用 1,716 个带权组合表示 `7^7` 个重采样；36 个单项和一个等权总体按 37 项家族计算探索区间，各家族不声明联合覆盖。

设计要求仍为每项 `Sharpest / 最快 .NET` 的校正单侧上界严格小于 1，全套几何均值上界不高于 0.90；探针公开超过这些阈值的全部项，Rust 各项上界超过 1.25／总体超过 1.10 也单列。**本入口固定输出 `diagnostic-only` 和 `performance_acceptance=false`，即使数值低于阈值也不授予正式验收。** 尚缺 A/A 稳定性资格、最短窗口门禁、独立 native 主进程和载体随机交错时间块，未包含关闭分层编译的完整优化 JIT，也未证明 PGO 稳态。GC 计数不包括 native 分配，暂停单位为 100 ns；分配／GC 计数不能代替进程总内存或池化保留内存。

本机需要 .NET SDK 10.0.302、运行时 10.0.10、Rust MSVC 和 Visual Studio x64 工具链。先按上文准备当前 Sharpest/Rust 库，再分别构建托管宿主：

```powershell
py -B -X utf8 benchmarks/sequence-loop-bounds/study.py prepare src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll artifacts/sequence-managed-native
dotnet restore benchmarks/sequence-loop-bounds/managed-timing/jit/ManagedJit.csproj --locked-mode
dotnet build benchmarks/sequence-loop-bounds/managed-timing/jit/ManagedJit.csproj -c Release --no-restore -o artifacts/sequence-managed-jit
dotnet restore benchmarks/sequence-loop-bounds/managed-timing/aot/ManagedAot.csproj --locked-mode
dotnet publish benchmarks/sequence-loop-bounds/managed-timing/aot/ManagedAot.csproj -c Release --no-restore -o artifacts/sequence-managed-aot

py -B -X utf8 benchmarks/sequence-loop-bounds/managed-timing/study.py run jit-pgo artifacts/sequence-managed-jit artifacts/sequence-managed-native/sharpest-o2.dll artifacts/sequence-managed-native/rust_o2.dll artifacts/sequence-managed-jit-results
py -B -X utf8 benchmarks/sequence-loop-bounds/managed-timing/study.py run nativeaot artifacts/sequence-managed-aot artifacts/sequence-managed-native/sharpest-o2.dll artifacts/sequence-managed-native/rust_o2.dll artifacts/sequence-managed-aot-results
py -B -X utf8 benchmarks/sequence-loop-bounds/managed-timing/study.py verify artifacts/sequence-managed-jit-results artifacts/sequence-managed-aot-results
py -B -O -X utf8 benchmarks/sequence-loop-bounds/managed-timing/study.py verify artifacts/sequence-managed-jit-results artifacts/sequence-managed-aot-results
py -B -X utf8 benchmarks/sequence-loop-bounds/managed-timing/test_study.py
py -B -O -X utf8 benchmarks/sequence-loop-bounds/managed-timing/test_study.py
```

每次 `run` 输出必须用新目录；退出码成功只表示进程记录完整。`verify` 联合检查完整任务表、文件指纹、实际进程／命令／版本、每个返回值、GC 窗口／总量和记录时长，并输出实际选择的 .NET 方案、探索区间、全部阈值超项及局限。回放支持移动后的归档，仍按原始路径核对当时的启动命令。采样方法、无效批次、版本身份和结果见[序列扫描 GC 补充诊断](../../docs/2026-12-29-序列扫描GC补充诊断.md)；输出和二进制仅保留在 Git 忽略的 `artifacts/`。
