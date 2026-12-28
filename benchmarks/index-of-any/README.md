# 双值搜索与 Rust 原生对照

`Kernels.sp` 提供 byte／char 双值 `IndexOfAny` 和普通标量循环，Rust 同时提供常规 iterator 和128位 SSE2 搜索。主对照是 Rust SSE2。整块加载有界、尾部逐元素扫描，不要求 AVX。四个导出使用相同的有效输入域；Sharpest 的外部参数形状检查成本包含在计时中，Rust 的 unsafe 导出由调用方保证参数有效。

```powershell
py -X utf8 benchmarks/index-of-any/study.py prepare src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll artifacts/search-study
# 停止构建和回归测试后再计时。
py -X utf8 benchmarks/index-of-any/study.py measure artifacts/search-study
py -X utf8 benchmarks/index-of-any/study.py verify artifacts/search-study > artifacts/search-report.json
```

prepare 使用新目录，冻结输入源码、策略、编译器指纹、工具版本与实际产物；O0／O2 逐返回值核对长度0至67、每个匹配位置、两种参数命中、偏移和空指针空视图。原生保护页、全部码元、int／bool、借用与资源回归位于编译器测试。

measure 顺序启动七个纯 Rust 原生宿主进程，检查 CLR 未加载；每个进程按180种形状执行10次预热与12组配对样本，按进程及样本轮换四个实现的测量顺序。v2 按预先已知的首匹配前缀长度（未匹配时为输入长度）确定固定批次数，避免大输入早退只执行极少调用；不按观察到的耗时自适应重采样。所有计时调用逐个核验完整返回值，并检查输入不变。极短调用含计时、外部调用与验证开销；大输入采用有限批次。它用于定位孤立搜索差距，不能作为完整应用达标门槛。

verify 从冻结产物重新执行正确性矩阵，核验所有指纹和样本形状，再报告每进程配对对数比的中位数及七进程几何均值；最小／最大进程比仅是描述性范围，不是置信区间。全部180项保留，不剔除短输入或不利结果。没有自动调门槛或重采样直到通过。

原始测量、IR、汇编、二进制与日志仅保存于忽略目录。普通源码与脚本构建不依赖历史批次；CSV 的完整调用验证应单独执行。

`csv-study.py` 在独立目录从指定 Git 版本导出标量读取器和依赖，构造明确分开的 before／after 源码树；after 只把物理行 CR／LF 搜索改为 IndexOfAny，Rust 同步使用 SSE2 搜索。脚本不修改生产模块；本轮生产读取器已采用通过门槛的 after 版本。它复用既有 CsvRowScan 原始 oracle、逐字段码元折叠、实际堆观察、原生计时宿主和固定统计门槛：

```powershell
py -X utf8 benchmarks/index-of-any/csv-study.py prepare artifacts/parent-cli/sharpest.dll src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll artifacts/csv-search-study --before-revision cfe925359e560f9b888b123e9f8cac9d56c93856
# 等待所有构建／测试结束。
py -X utf8 benchmarks/index-of-any/csv-study.py measure artifacts/csv-search-study
py -X utf8 benchmarks/index-of-any/csv-study.py verify artifacts/csv-search-study > artifacts/csv-search-report.json
```

prepare 的首个 CLI 应由修改前的干净父版本构建，第二个由当前候选构建。`--before-revision` 默认为 HEAD；生产代码采用后须明确指定含标量读取器的版本，并确保本地可读取该 Git 提交。源码修补点变化时脚本拒绝构造模糊候选。每项及聚合的父版保护上界为1.03，Rust 主对照上界为1.10；保留全部失败。CSV 输出折叠消费每个字段码元，但哈希不具有无碰撞证明；不能据此代替完整语言验收或据小改动直接采用读取器。

`compare.py` 用于后续编译器迭代：同一原生进程载入父版、候选和 Rust SSE2，按进程轮换三个 DLL 的加载顺序、按进程和样本轮换三个实现，保留相同的180项、预热、采样与前缀批次数；不把两个独立批次冒充父版配对测量。父版和候选各自的 O0／O2 正确性矩阵都重新执行，计时 Rust 主对照的 `.text` 与宿主代码逐字节核对。PE 时间戳、调试身份和 O0 中的源码路径可能不同，因此不以整个 Rust 镜像的字节相等作为代码相等的条件。完整指纹仍各自冻结。

```powershell
py -X utf8 benchmarks/index-of-any/compare.py prepare artifacts/parent-cli/sharpest.dll src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll artifacts/search-compare
# 等待所有构建／测试结束，再顺序执行两套计时。
py -X utf8 benchmarks/index-of-any/compare.py measure artifacts/search-compare
py -X utf8 benchmarks/index-of-any/compare.py verify artifacts/search-compare > artifacts/search-compare-report.json
py -X utf8 benchmarks/index-of-any/csv-study.py prepare artifacts/parent-cli/sharpest.dll src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll artifacts/csv-compiler-compare --same-reader
py -X utf8 benchmarks/index-of-any/csv-study.py measure artifacts/csv-compiler-compare
py -X utf8 benchmarks/index-of-any/csv-study.py verify artifacts/csv-compiler-compare > artifacts/csv-compiler-report.json
```

`--same-reader` 让 CSV 两侧从同一 Git 版本取得完全相同的已接入读取器，仅更换编译器；Rust 仍使用 SSE2 搜索，统计门槛不变。此模式默认 HEAD，也可显式指定 `--before-revision`。未提供该选项时仍是原有的标量／接入采用实验。

后续原生搜索候选可在原有描述性协议外使用 `protect.py`：先完成 `compare.py prepare`，再依次执行 `protect.py prepare <目录>`、等待所有构建／测试结束、`protect.py measure <目录>`、`protect.py verify <目录>`。prepare 必须早于任何采样，另行冻结保护策略与配对准备指纹，不改变旧 compare.py 的180项、批次数或采样顺序。

保护家族为180个案例及all180／char90／byte90三个聚合，每个比较家族各183项、每项单侧alpha=0.05/183。七进程配对对数比使用精确1,716种加权bootstrap组成；父版逐项及聚合上界≤1.03，Rust各聚合上界≤1.10。Rust单项上界>1.25单独保留待解释，不能从结果中删掉；该局部搜索保护不替代完整CSV、语言与内存门槛，也不声称两个比较家族或上下界合并的总体置信水平。

`late-byte-tail.patch` 保存一次未采用的 byte／bool 尾部候选，仅供在独立源码副本应用并构建独立 CLI；生产源码没有启用它。候选虽缩短 byte 函数并改善父版聚合，仍未通过预先冻结的 Rust 和父版保护，没有重新采样或放宽条件。复现时保留干净父版 CLI，使用独立候选 CLI 执行上述 prepare／measure／verify；完整结果与七项失败见 [byte 标量尾部记录](../../docs/2026-12-27-byte标量尾部.md)。

Rust 库和宿主的构建显式将冻结源码目录映射为 `/sharpest-search`，避免父版／候选的目录名进入 panic 路径后改变控制镜像的代码引用。两侧实际宿主和 Rust `.text` 仍必须逐字节相同，原有一致性检查保持。

`vector-end.patch` 保存另一次未采用的编译器候选：在搜索循环前计算完整向量块的终点，以递增索引比较替换每轮剩余长度相减。它同时影响单值／双值搜索及共享 byte 内核的 bool。只在独立源码副本应用、构建候选 CLI；生产编译器保持原实现。复现须同时使用[单值配对协议](../index-of/README.md#单值搜索配对计时)、本目录的双值保护及 `csv-study.py --same-reader` 完整调用协议；不能仅凭 char 函数缩小就采用。结果和边界见[搜索整块终点验证](../../docs/2026-12-28-搜索整块终点验证.md)。

双值搜索的独立 A/A 资格及 Rust 基线入口见 [search-calibration](../search-calibration/README.md)：保留全部180项，以字节相同的两份Sharpest DLL、固定长窗口和镜像平衡顺序验证测量；不修改本文件所述旧协议或旧结果。
