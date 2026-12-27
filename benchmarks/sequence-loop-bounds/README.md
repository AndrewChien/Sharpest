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
