# List.RemoveAt 与 Rust Vec::remove

完整任务先按输入构造容量固定的集合，执行若干次有序删除，读取全部幸存元素，再释放剩余资源。每次删除前的元素值、删除后的长度和最终顺序均进入完整32位返回值。标量／唯一 class 分别对照 Rust i32／Box；Rust 显式 drop 已删除的 Box。

```powershell
dotnet build Sharpest.sln -c Release --no-restore
py -B -X utf8 benchmarks/list-remove-at/probe.py prepare src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll benchmarks/results/list-remove-at-new
py -B -X utf8 benchmarks/list-remove-at/probe.py verify benchmarks/results/list-remove-at-new
py -B -X utf8 -O benchmarks/list-remove-at/probe.py verify benchmarks/results/list-remove-at-new
Push-Location benchmarks/list-remove-at
py -B -X utf8 -m unittest test_probe
py -B -X utf8 -O -m unittest test_probe
Pop-Location
```

prepare 要求新目录；不会覆盖冻结结果。共享构建／清单函数来自 `benchmarks/named-arguments/probe.py`，随输入复制为 `source/shared.py`，冻结后可独立回放。verify 先核验完整清单，再实际加载所有六库重跑，不把保存的结果当成执行。

固定 x86-64 基础 CPU／特性，O0/O2 正常 Sharpest、正常 Rust 和独立 Rust allocator 观察库。独立 Python 列表模型覆盖边界、溢出种子、全部删除／不删除和固定随机输入。观察库包装 System，计数窗口覆盖构造到最终释放；cfg 限定的 black_box 保留实际集合／Box 地址，不进入正常代码。记录初次分配、重分配、释放、累计请求、结束存活和请求后峰值，删除自身应不产生分配或重分配。

Sharpest 真实事件轨迹在编译器测试中独立断言，含中间拥有元素立即释放、搬移后不重复释放、动态 string、变体和填毒备用空间。allocator 内部开销／瞬时峰值、栈、RSS、正式速度及编译速度不在本探针结论范围；PE 的代码长度也不能代替运行时间。
