# 显式消费迭代与 Rust Vec::IntoIter 对照

日期：2026-12-24。主参照始终是 Rust。本轮接通 RFC 0019 的拥有迭代器及消费 foreach；没有新增计时、进程内存或完整语言验收结论。

## 产物与复核

初批：`benchmarks/results/2026-12-24-iteration-win-x64`。最终批次：`benchmarks/results/2026-12-24-iteration-scopes-win-x64`。初批之后修正相邻 foreach 重用变量名的绑定问题，新增共用回归；保留两批源码及实际产物。作用域修复没有改变本组三个内核的机器码。

```powershell
pwsh -NoProfile -File eng/iteration-codegen.ps1
py eng/verify-iteration-codegen.py benchmarks/results/2026-12-24-iteration-scopes-win-x64
py benchmarks/results/2026-12-24-iteration-scopes-win-x64/inspect-functions.py
py benchmarks/results/2026-12-24-iteration-scopes-win-x64/inspect-iteration.py
```

双方使用相同 C ABI int 输入/输出、Windows x64、x86-64 基线、O2，无 LTO/PGO。Rust 固定 1.98.1，自带 LLVM 22.1.8；Sharpest LLVM 20.1.2。每批保存实际调用 DLL、输入/优化 IR、同次 Rust 汇编、实际 DLL 的 dumpbin 反汇编和 PE 元数据。每批 210 个输出及 57 项源码/产物指纹由独立 Python verifier 核对。

## 工作负载与实际机器码

先构造所有元素，再消费由 seed 决定的前缀；break 所在轮取得的元素和剩余后缀均须清理。元素数输入为 -1、0、1、2、31、257、4096，负数统一按零处理；seed 含 int 两端及 0、7 等五种输入。oracle 直接求取使用前缀的标量和，不执行被测消费与后缀清理。

| 导出/函数 | 行为 | Sharpest 函数 B | Rust 函数 B |
| --- | --- | --- | --- |
| nodes | List/Vec 中的唯一 Leaf，转交给消费函数 | 41 | 88 |
| arrays | 拥有数组/Box 切片转换后再消费 | 115 | 178 |
| entries | 内嵌两个 Leaf 拥有句柄与 int，消费 Left 字段并读取其他字段 | 576 | 633 |
| 共同的 consume helper | 读取前缀、释放当前项并清理剩余后缀 | 200 | 238 |

导出范围来自实际 PE `.pdata`。nodes/arrays 的构造与消费 helper 没有计入其导出函数大小；consume 行同样不含构造函数和 allocator helper。`inspect-iteration.py` 从 nodes 的实际 call/尾跳目标定位消费函数，并直接解码 PE 中的相对地址，避免只比较名字或 wrapper。

三个 Sharpest 导出没有 alloca；Rust nodes/arrays/entries 分别有 2/2/1 个。Sharpest 的消费 helper 同样没有 alloca、store、分配调用或重复迭代越界终止调用，原始输入 IR 中的 next 防护在正常循环被消除，游标与当前元素留在寄存器中。后缀清理仍从实际游标开始，未靠清空全部前缀槽位实现。Rust helper 也无 alloca，采用不同的指针游标、调用协议和清理路径。

这些数据描述实际代码生成，不能从字节数、alloca 数或调用方式推导速度。Sharpest 仍有不同的空值检查、循环形状和 allocator 调用，Rust 的调用/展开选择也不同。本轮没有实际采样耗时。

## 布局、资源和差距

Sharpest OwnedIterator 为 `{ptr,i32 length,i32 next}`，16 B、align 8、偏移 0/8/12；本批 Rust Vec::IntoIter 为 32 B、align 8。双方都保留原分配基地址以便最终释放。长度范围、游标表示、容量信息和分配器协议不同，不能把这个句柄差异当作完整堆或进程内存优势。双方 Leaf 句柄均 8 B、payload 4 B；Entry stride 24 B、align 8、字段偏移 0/8/16。

IntoIter 本身不增加分配、不缩容；List 备用空间保留但不读取/drop。24 条新增手写原生资源轨迹在 O0/O2 各自执行，核对实际地址、分配字节、释放顺序、累计与峰值 payload；List 未初始化空间填入 0xA5。返回当前元素的轨迹证明后缀和缓冲区先释放，返回元素继续由调用方拥有。观察模式保留可观察分配，只作正确性证据。

arrays 导出仍保留上轮 IntoArray 缩容的条件路径：Sharpest 为分配/复制/释放，Rust 使用 realloc。当前工作负载把容量填满，不能把保留的条件调用当成每次实际发生；也不能据此声称未来有备用容量的转换具有相同成本。扩容策略、原地 realloc 和实际 allocator/进程内存仍待继续对齐。

九套既有机器码回归的整个 Sharpest `.text` 与冻结历史产物逐字节相同：steady 482 B、owned 1715 B、ref-locals 607 B、borrow-returns 463 B、arrays 694 B、spans 937 B、owned-arrays 860 B、lists 1828 B、into-array 2166 B。源码、对照 DLL、重建产物、日志与指纹保存在最终批次 `regression/`；它不等于重新测过速度或内存。

最终完整回归、TRX、源码与编译器身份快照保存在最终批次 `verification/`。首次专项验证有两项诊断代码预期写错，已按实际只读借用/迭代绑定规则修正；作用域修复前的完整回归主动中止，不计入最终通过数量。历史 Copy struct 慢 Rust 约 6.7%、borrowed 递归的 7 进程中位比约 1.0651 继续保留，不以本轮代码生成结果覆盖。
