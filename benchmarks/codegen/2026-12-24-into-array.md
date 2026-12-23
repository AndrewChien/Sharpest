# List 消费转换与 Rust Box 切片对照

日期：2026-12-24。主参照始终是 Rust。本轮接通 RFC 0018 的 `List<T>.IntoArray()`，验证运行时有效前缀转成拥有数组；没有计时、进程内存或完整语言验收结论。

## 可复核产物

批次：`benchmarks/results/2026-12-24-into-array-win-x64`。

```powershell
pwsh -NoProfile -File eng/into-array-codegen.ps1
py eng/verify-into-array-codegen.py benchmarks/results/2026-12-24-into-array-win-x64
py benchmarks/results/2026-12-24-into-array-win-x64/inspect-functions.py
```

Sharpest 与 Rust 使用相同 C ABI int 输入/输出、Windows x64、x86-64 基线、O2，无 LTO/PGO。Rust 固定 1.98.1，自带 LLVM 22.1.8；Sharpest LLVM 20.1.2。`native/` 保存真实被调用 DLL、输入/优化 IR、同次 Rust 汇编及实际 DLL 的 dumpbin 反汇编和 PE 元数据。`summary.json` 保存 57 项源码/产物指纹；`codegen-verification.json` 独立核对 210 个输出及全部指纹。

## 工作负载与结果

| 导出 | 操作 | Sharpest 导出函数 B | Rust 导出函数 B |
| --- | --- | --- | --- |
| full | 填满运行时容量的 List/Vec，再消费为数组/Box 切片 | 247 | 272 |
| spare | 根据 seed 提前停止填充，转换有效前缀 | 285 | 270 |
| entries | 每项内嵌两个 Leaf 拥有句柄和 int，转换有效前缀 | 598 | 603 |

每项验证 7 个 count（含负数、零、1、2、31、257、4096）和 5 个 seed（含 int 边界），两个实现共 210 输出。负 count 统一按零处理。独立 Python oracle 直接计算加权和及三层递归的闭式结果；不执行被测递归或消费实现。

函数范围从实际 PE `.pdata` 读取，含函数内部失败分支，**不含独立 helper**。full/spare 均调用转换加读取/清理 helper；不能用表中较少字节证明更小的完整内核或更高速度。三个 Sharpest 导出无 alloca，Rust 各有一个；这也不替代计时。整个 DLL 的 `.text` 混有双方不同运行库，不能拿它替代同任务闭包体积验收。

## 成本与差距

满容量转换只转交原缓冲区，空但有容量的转换只释放原缓冲区；这两条转换均不新增分配。缩容当前申请精确的 Count 缓冲区、memcpy 有效前缀、仅释放旧分配，不执行元素 drop。原生 O0/O2 资源观察分别覆盖 15 条新增手写轨迹，带 0xA5 的备用空间不能被读取或清理。

Rust 的转换 helper 和 entries 优化 IR 中存在实际 `__rust_realloc` 缩容调用；Sharpest 暂无这个路径，使用 allocate/copy/free。因而 Sharpest 的缩容轨迹明确同时保留新旧缓冲区，Rust 是否原地缩容须由 allocator 的实际行为决定。本轮不声称分配路径等价，不从 IR 推导实际峰值内存，也不把未计时的短代码解释为胜过 Rust。

双方数组/Box 切片句柄均为 16 B、align 8；长度字段分别为 i32/usize。Leaf 句柄均 8 B、payload 4 B；Entry stride 24 B、align 8、字段偏移 0/8/16。布局相同的部分不能外推为完整堆占用相同。

八套既有机器码回归的整个 Sharpest `.text` 与冻结历史产物逐字节相同：steady 482 B、owned 1715 B、ref-locals 607 B、borrow-returns 463 B、arrays 694 B、spans 937 B、owned-arrays 860 B、lists 1828 B。源码、对照 DLL、重建产物、日志与指纹保存在批次的 `regression/`。它证明本次转换功能未改变这八套历史机器码，不等于重新测过速度或内存。

历史 Copy struct 慢 Rust 约 6.7%、borrowed 递归的 7 进程中位比约 1.0651 继续保留。本轮完成消费转换基础；消费迭代和缩容/扩容的 realloc 成本仍须后续实现和实测。
