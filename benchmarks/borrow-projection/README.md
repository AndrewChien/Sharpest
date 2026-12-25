# 动态引用的固定字段恢复

`Kernels.sp` 和 Rust `main.rs` 提供两个正常路径等价的任务：

- `fields` 在两个内嵌 Pair 中选择一个，通过同一 ref 移出并写回 Left Node。
- `rebuild` 移出被选 Pair，逐字段写回 Left/Right；Rust 使用安全的 `std::mem::replace` 完成整体替换。

每次调用初始值为 `(seed & 65535,3)` 和 `(5,7)`。每轮 Left 更新为 `(17*old.Left+i)&65535`，rebuild 的 Right 另更新为 `(old.Right+i+3)&65535`，最终返回四个字段值的异或。Rust 用 wrapping 算术；两方负数/零 count 均不执行循环。

```powershell
./eng/borrow-projection-codegen.ps1 -OutputDirectory benchmarks/results/my-borrow-projection-run
py -X utf8 eng/verify-borrow-projection.py benchmarks/results/my-borrow-projection-run
py -X utf8 eng/check-borrow-projection.py benchmarks/results/my-borrow-projection-run
py -X utf8 -O eng/check-borrow-projection.py benchmarks/results/my-borrow-projection-run
```

入口固定 Windows x64、x86-64、Sharpest LLVM 20.1.2、Rust 1.98.1。O0/O2 两种配置、两种实现、两个导出、七档 count 和五档 seed 共 280 输出，由宿主和 Python 分别计算预期值。保存实际 DLL、Sharpest 前后 IR、Rust IR/汇编和实际双方 DLL 的反汇编，不限制任一侧消除分配。

fields 的常量 Right 节点会被两侧优化掉；不能把源码中的四次初始分配当成优化产物的实际分配数。rebuild 的两个字段都变化，优化后仍保留四次初始分配与每轮两次新分配/旧值释放路径。

Rust 安全引用不会暂存未初始化的 Box/Pair，所以以 `mem::replace` 表达同一轮的转移。Sharpest 逐字段写回、Rust 先计算标量再构造整体，分配及标量求值顺序有所不同；本实验不包含分配失败恢复、用户析构或展开路径的等价性。

冻结批次为 `benchmarks/results/2026-12-25-borrow-projection-win-x64/primary/`。本实验不计时，也不测实际堆事件或进程内存；语义资源验证与代码生成分析见 `benchmarks/codegen/2026-12-25-borrow-projection.md`。

实际计时入口为 `eng/measure-borrow-projection-costs.ps1 -OutputDirectory <全新目录>`，使用上一轮冻结 DLL，并以 Rust 为主对照、同一 `.sp` 的 .NET JIT 为补充。计时结果、实际堆调用和明确的 GC 速度失败见 `benchmarks/codegen/2026-12-25-borrow-projection-costs.md`。复核入口为 `eng/check-borrow-projection-costs.py`；测量前须保留固定父批次。
