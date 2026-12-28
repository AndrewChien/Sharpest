# 双值搜索 A/A 校准与 Rust 主对照

本入口针对现有 `IndexOfAny` 双值搜索，保留 byte／char、15 种长度和未命中／首／中／末／两值同时命中／两搜索值相同，共 180 项。先从当前源码构建 Sharpest 与 Rust O0/O2 并检查完整返回值，再把同一个发布 Sharpest DLL 复制为 a／b 两份；Rust SSE2 是性能主对照。

```powershell
dotnet build Sharpest.sln -c Release
py -B -X utf8 benchmarks/search-calibration/test_calibrate.py
py -B -O -X utf8 benchmarks/search-calibration/test_calibrate.py
py -B -X utf8 benchmarks/search-calibration/calibrate.py prepare src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll artifacts/search-aa-prepared
py -B -X utf8 benchmarks/search-calibration/calibrate.py verify-prepared artifacts/search-aa-prepared
# 等待全部构建、测试和其他基准结束，只运行一个正式批次。
py -B -X utf8 benchmarks/search-calibration/calibrate.py run artifacts/search-aa-prepared artifacts/search-aa-measured
py -B -X utf8 benchmarks/search-calibration/calibrate.py verify artifacts/search-aa-measured
py -B -O -X utf8 artifacts/search-aa-measured/prepared/source/calibrate.py verify artifacts/search-aa-measured
```

需要 Windows x64、项目 .NET／LLVM、Rust MSVC 工具链及 Visual Studio C++ 工具，所有输出目录须全新。普通克隆不依赖历史结果。准备会冻结当前搜索源码、原构建正确性校验器、原生 PE／环境辅助函数、宿主与 Python 模型测试；冻结入口可离开仓库独立 verify。源码依赖来自 `index-of-any/study.py` 和 `writable-exports/hot_timing.py`，准备时分别保存为 `source/study.py`／`source/native_helpers.py`，不修改原有协议或历史归档。

双方固定 x86-64 CPU、SSE2 基线，显式禁用 SSE3／SSSE3／SSE4.1／SSE4.2／AVX／AVX2／BMI1／BMI2，保留不同 LLVM 版本的影响。保存真实构建命令、Sharpest 代码生成环境、Rust 编译单元参数、同次 IR／对象／DLL／汇编／反汇编、编译器依赖身份和工具版本。Sharpest 安全导出的指针／长度检查仍保留；Rust unsafe 导出由调用方保证有效，仅比较共同有效输入域。

原生四参数函数指针按真实 ABI 调用。记录实际进程／线程、创建时间、QPC、进程／线程 CPU 时间、固定亲和性、已加载模块路径／基址／真实导出地址、宿主调用循环地址及 CLR 缺席。主线程固定到 mask=4 的处理器，开始和结束均检查；不能由线程固定推导其他进程或同核线程没有干扰，采样前后另存机器、功耗策略、环境和后台进程快照。

每个进程／用例采用六个镜像样本对，六种角色顺序各出现两次，各角色在每个位置恰好四次，每个有向相邻关系恰好四次。固定 LCG 和 multiply-high 索引打乱用例、标签及顺序；这不是样本统计独立性的证明。7 个进程顺序运行，每项 12 样本、每侧 2 次预热。准备阶段另在全部 7 个顺序上以 128 次／窗口运行全部样本，校验原生实现与 Python 独立重建的完整调度；检查批次不混入计时样本。

预算固定为 `clamp(64Mi / max(首次命中前缀长度, 1), 256, 2Mi)` 次调用；未命中使用整个长度。每次返回值保存到独立 i32 槽，最多 8 MiB。计时包含间接调用、搜索及返回值写入；分配、初始化、逐值检查、完整来源及哨兵比较、RLE 序列化均在窗口外。每个返回值都被检查，RLE 保留全部完整标量值与连续重复次数，不使用折叠哈希代替结果。窗口后比较整个来源及两端哨兵；这仍不等于通用内存安全证明。

每进程取六个镜像对的平均对数比的中位数，再对 7 进程取几何均值；各聚合对用例等权。保留全部单项、all180／char90／byte90 及进程原始对数比。精确枚举 1,716 种多项式 bootstrap 组成，权重和为 7^7；两个比较家族（b/a 和 a/Rust）共 183×2 个区间，各尾使用 `.05/(2*183*2)` 的名义 Bonferroni 预算，不宣称精确覆盖保证。

A/A 通过须同时满足：a／b 完整 DLL 逐字节相同；183 个 b/a 区间全部位于 `[1/1.03, 1.03]`；每个区间的上界／下界 ≤1.03；每个正式窗口 ≥1 ms。任何失败完整报告，不重采、不剔样、不放宽门槛。即使校准失败，a/Rust 全部结果和上界 >1.25 的差距仍保留为受限诊断。

本入口校准当前测量，不测试或采用生产优化。重复使用同一来源和逐返回值写入属于独立微基准范围，不代表流式访问、完整 CSV、分配／进程内存、GC、启动或编译速度验收；通过 A/A 也不能追溯使旧批次通过。逐轮数据与失败统一写入 docs，原始产物只放忽略目录。

## 同批候选比较

`compare.py` 和 `compare_host.rs` 另行提供四角色协议：父版 a／父版相同副本 b／候选 after／Rust。旧 `calibrate.py`、三角色宿主与旧批次保持。两侧先各完成上述全新 prepare，再执行：

```powershell
py -B -X utf8 benchmarks/search-calibration/test_compare.py
py -B -O -X utf8 benchmarks/search-calibration/test_compare.py
py -B -X utf8 benchmarks/search-calibration/compare.py prepare artifacts/search-parent-prepared artifacts/search-candidate-prepared artifacts/search-paired-prepared
py -B -X utf8 benchmarks/search-calibration/compare.py verify-prepared artifacts/search-paired-prepared
# 等待全部构建、测试和其他基准结束。
py -B -X utf8 benchmarks/search-calibration/compare.py run artifacts/search-paired-prepared artifacts/search-paired-measured
py -B -X utf8 benchmarks/search-calibration/compare.py verify artifacts/search-paired-measured
py -B -O -X utf8 artifacts/search-paired-measured/prepared/source/compare.py verify artifacts/search-paired-measured
```

全部180项和调用预算保持，7进程、8样本、每角色2预热。每项含四个镜像 Williams 对，四种不同顺序各两次，每角色在每个位置两次、每个有向邻接两次；不声称覆盖全部24种排列。每进程取四个镜像对的平均对数比中位数，跨进程及聚合算法沿用原意；三比较家族各183项，每尾名义预算 `.05/(2*183*3)`。实际调度、四份完整加载地址和每次返回值逐项核对，准备阶段另以128次／窗口完整遍历全部7种进程调度。

同批 b/a 必须通过原有3%带、区间宽度和1ms窗口资格；after/a 的每项与聚合上界≤1.03，after/Rust的每个聚合上界≤1.10。任何一项失败都阻止本协议的局部采用条件，Rust单项上界>1.25完整保留；完整语言、CSV、单值搜索、资源和内存等验收继续独立。两侧Rust源码／工具／`.text`须相同，实际加载的Rust整个文件严格绑定父版准备；不同准备路径可能改变链接调试记录，不能把完整DLL不同误写成相同。

`scalarize-byte-tail.patch` 保存一个独立编译器候选及四项穷举行为检查：只在默认O2后识别带搜索尾部标记的两个byte相等比较，将常量lane提取恢复为标量比较，并只清理受影响函数。它不启用旧延后内联候选，不新增ISA／分配／帮助函数调用。生产编译器没有启用此补丁。可在全新隔离checkout应用并构建候选CLI，然后按上述两侧准备和同批比较验证；详细结果与采用边界见[byte尾部标量化候选](../../docs/2026-12-28-byte尾部标量化候选.md)。历史失败数据不得修改或替换。
