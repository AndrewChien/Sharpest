# 多来源借用的 Rust 主对照

`Kernels.sp` 包含 scalar、fields、owned 三个动态选择内核；`Retained.sp` 增加两个拥有对象集合，在更新和校验和完成前保留全部对象。Sharpest 源码使用 `.sp`；`Probe.cs` 和 `host/Program.cs` 是测量宿主。Rust 的 `costs.rs` 通过 `include!` 复用原有 `main.rs`，新增对应的 retained 导出。

新的正确性、计时、原产物堆观察和独立进程内存批次：

```powershell
./eng/measure-multi-source-borrow-costs.ps1 -OutputDirectory 'benchmarks/results/<全新批次目录>'
```

需要项目固定的 Windows x64/MSVC/LLVM、.NET SDK 和 Rust 1.98.1 工具链，以及 Python。入口拒绝已有目录；O0/O2 均构建并反汇编双方 DLL。默认以 `2026-12-25-conditional-ref-win-x64/verification` 的完整回归作为未改编译器的依据；若编译器实现已改变，须先完成新的完整回归，并以 `-ParentGateDirectory` 指定对应目录。检查器要求全部编译器源码、项目和两个根配置与该回归输入匹配，不能用旧回归为新实现背书。

宿主直接将两个 `.sp` 加入 C# Compile 项，行为核对会真正运行共享源码。check、costs、heap、memory 各用独立进程；计时不安装堆 hook。14 个计时进程组成七个交替运行顺序的 Sharpest/Rust 配对块；每进程十次每案例预热、十五轮案例乱序。八项案例覆盖 count=257/65536，批次数在原始记录和报告中保留。所有被计时输出逐项验证并保存，不以总和替代。

历史冻结批次可离线复核，无须编译或执行 native DLL：

```powershell
py -X utf8 eng/check-multi-source-borrow-costs.py benchmarks/results/2026-12-25-multi-source-costs-win-x64
py -O -X utf8 eng/check-multi-source-borrow-costs.py benchmarks/results/2026-12-25-multi-source-costs-win-x64
```

亦可使用该批次 `verification/eng/` 中的最终检查器。移动归档时保持它与所引用父回归目录的相对位置。最终 `archive.json` 覆盖全部归档文件；`provenance.json` 关联原始测量的 81 项源码、宿主、DLL、IR 和反汇编。历史 Windows 反斜杠路径只在读取时规范化，原记录保留。指纹提供可追溯性，不是对恶意重写整个归档的认证。

统计以进程内中位数为单位，七对进程做成对对数 bootstrap。八案例及其几何均值共九项；单侧上、下界分别作 Bonferroni 校正，不能称为联合双侧 95% 区间。模块内 HeapAlloc/HeapFree/HeapReAlloc 观察只记录请求与 HeapSize；无 hook 的进程内存记录包括宿主、映像和 allocator，不能当作纯存活堆。

本批结果、局限与复核细节见 `../codegen/2026-12-25-multi-source-borrow-costs.md`。本轮编译器实现不变；本机八项结果不替代完整语言、跨主机或快于 GC 对照的验收。
