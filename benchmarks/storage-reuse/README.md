# 私有对象存储复用对照

本实验沿用 `benchmarks/borrow-projection/Kernels.sp` 的 fields/rebuild 固定任务与原有 Rust 产物，评估 [RFC 0038](../../docs/rfcs/0038-private-storage-reuse.md) 的存储复用及栈提升。Rust 是主要性能、内存与代码生成对照；旧版 Sharpest 用来隔离本次编译器变化，同源码 .NET JIT 提供补充比较。

## 运行

从仓库根目录执行，使用新的输出目录：

```powershell
.\eng\measure-storage-reuse.ps1 -OutputDirectory benchmarks/results/my-storage-reuse-run
py -X utf8 eng/check-storage-reuse.py benchmarks/results/my-storage-reuse-run
py -X utf8 -O eng/check-storage-reuse.py benchmarks/results/my-storage-reuse-run
```

测量脚本默认先调用 `eng/verify-storage-reuse.ps1`，构建 Release、冻结验证输入和程序集指纹，再运行完整验证。也可通过 `-ValidationDirectory` 指定本轮已完成的验证目录；脚本会核对输入与程序集没有变化。失败或中断的验证不能作为通过证据。

实验依赖冻结基线 `benchmarks/results/2026-12-25-borrow-projection-costs-win-x64/`。Rust 和旧 Sharpest DLL 从该目录原字节复制，不重新编译，也不修改它们的优化、分配器或任务。计时宿主也复用该批冻结产物。

## 范围

- 候选 dev/release、Rust 和旧版的边界输出，与同源码 C# 以及独立 Python oracle 核对。
- 七组旋转顺序的四方独立进程计时。每进程先预热，四个案例各保留十五批；逐次检查输出，保留全部 GC 计数和较慢样本。
- 保存实际计时 DLL、Sharpest 前后 IR、Rust 同产物 IR/汇编、双方实际 DLL 反汇编及 PE 信息。
- 额外对字段恢复和 `Scalar.sp` 控制输入做完整 CLI 原生构建计时：每种配置先预热两次，再交替运行七对，比较默认管线与显式 `default<O2>`。包含编译器启动、前端、后端、IR 写入和链接；文件系统与依赖缓存已热，不代表 Rust 构建速度、冷缓存构建或增量编译。
- 每个运行比较家族包含四个案例及一个总体，分别作多重比较校正。构建比较另成家族，不合并宣称整体置信水平。

候选 DLL 的空导入表与纯标量内核提供该产物没有堆调用路径的静态证据。本实验不新增进程峰值、allocator 观察、启动时间或完整语言验收结论。旧批次中的 .NET 速度失败继续保留，新的结果只能支持本次固定任务。
