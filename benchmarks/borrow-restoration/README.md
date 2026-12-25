# 动态引用移出与写回

`Kernels.sp` 使用条件 ref 返回在两个拥有 Node 中选择一个位置，移出旧 Node，再通过同一个 ref 写入新 Node。Rust 主对照用 `std::mem::replace` 完成等价的拥有值替换。每轮更新 `(17 * old.Value + i) & 65535`，最终返回两个值的异或。

Rust 不能在两个独立语句之间留下未初始化的安全 `&mut Box<Node>`，所以用标准库的原子替换表达同一轮的转移。Sharpest 在计算新对象初始值前完成分配，Rust 源码先计算标量 next；本实验不包含分配失败恢复或用户析构，不把失败路径声称为语义等价。双方均允许正常优化，不人为阻止分配消除。

从仓库根目录构建一个全新的证据批次：

```powershell
./eng/borrow-restoration-codegen.ps1 -OutputDirectory benchmarks/results/my-borrow-restoration-run
```

入口固定 Windows x64、x86-64 CPU、Sharpest LLVM 20.1.2、Rust 1.98.1，生成 O0/O2 的实际 DLL、IR、Rust 汇编和双方反汇编。`Probe.cs` 在两个配置下分别调用双方导出，对七档 count 和五档 seed 独立计算预期值，共核对 140 个输出。负数/零 count 不执行循环。

离线复核与证据破坏检查：

```powershell
py -X utf8 eng/verify-borrow-restoration.py benchmarks/results/my-borrow-restoration-run
py -X utf8 eng/check-borrow-restoration.py benchmarks/results/my-borrow-restoration-run
py -X utf8 -O eng/check-borrow-restoration.py benchmarks/results/my-borrow-restoration-run
```

2026-12-25 的最终批次位于 `benchmarks/results/2026-12-25-borrow-restoration-win-x64/primary-final/`。本实验检查正常返回的值与代码生成，没有计时、实际堆事件或进程内存验收；语义与资源回归另见同批 `verification/` 和 `benchmarks/codegen/2026-12-25-borrow-restoration.md`。
