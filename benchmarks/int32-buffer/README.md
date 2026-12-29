# 外部 Int32 缓冲区与 Rust 对照

复用 [Api.sp](../../examples/int32-buffer/Api.sp) 的真实 C ABI，一次转换并返回完整整数批次。Rust 是主对照，双方在相同 Windows x64 CPU／编译单元特性下各构建 O0／O2；保留 Rust 同次编译的优化前后 bitcode、实际对象、IR、汇编及链接导入。

```powershell
dotnet build src/Sharpest.Cli -c Release --no-restore
py -3 benchmarks/int32-buffer/study.py prepare src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll artifacts/int32-buffer-study
py -3 benchmarks/int32-buffer/study.py verify artifacts/int32-buffer-study
py -3 -O benchmarks/int32-buffer/study.py verify artifacts/int32-buffer-study
py -3 -m unittest discover -s benchmarks/int32-buffer -p test_study.py
py -3 -O -m unittest discover -s benchmarks/int32-buffer -p test_study.py
```

输出目录必须不存在；失败时保留整个目录，重试使用新目录。普通复现不依赖历史产物。prepare 冻结编译器闭包、源码／验证器依赖、构建命令、工具版本、输入、完整输出、资源观察和指纹；verify 先验证完整清单，再逐项重算并调用实际 DLL 复核。归档回放可以直接执行冻结的 `source/study.py verify <归档目录>`。

664 项覆盖空／短／向量块边界／4096 和 4097 元素、四种 seed、容量不足／足够／多余、out 同址及覆盖输入／目标。核对每个返回值、written、checksum、全部输入／输出、两端及未用尾部哨兵。所有外部存储已初始化，调用期间固定；Sharpest 的非法描述符与混合元素重叠另由语言测试以实际子进程、未使用参数和双侧保护页覆盖。

资源宿主复用既有模块 IAT 观察器，每个 DLL 先从自己的 HeapAlloc／HeapFree 导入执行一次真实 17 B 正控制，再逐任务观察 transform。单独导出的 HeapControl 仅保留分配器导入，不参与 transform；对照报告也区分控制和目标。计数范围仅为该模块的 HeapAlloc／HeapFree／HeapReAlloc 请求与 HeapSize 块范围，不能覆盖间接外部 DLL、宿主分配、分配器元数据、栈或总进程内存。正常目标路径的代码检查与完整结果共同约束解释。

本工具不计时，`performance_acceptance=false`。对象符号范围包含对齐，并不等于完整调用路径、最小部署体积或栈占用；不能据此宣布 Rust 级性能／内存或快于 GC。后续批量与逐次边界成本测量仍需独立原生载体、A/A 资格、完整结果和正式时间窗口。
