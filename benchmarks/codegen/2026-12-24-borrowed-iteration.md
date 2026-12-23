# 集合借用遍历：Rust 主对照与重复边界检查修正

日期：2026-12-24。基线为 Rust，.NET 未参与本轮生成代码比较。此记录限定功能、实际生成代码、请求 payload 布局与资源事件，不包含计时、完整进程内存或发布门槛结论。

## 输入与产物

`benchmarks/borrowed-iteration` 包含三个运行时 count/seed 内核：integers 以 ref foreach 初始化拥有 int 数组，再普通遍历读取；mutate 逐项构造有备用容量的 Point List，获取后 3/4 的 Span，ref 修改后 ref readonly 求和；nodes 构造拥有 Leaf 集合，普通借用遍历带提前退出，循环后继续读取原集合。Rust 分别使用 Box<[i32]>、Vec<Point> / &mut [Point] 和 Vec<Box<Leaf>> 的 iter/iter_mut。未禁止任一方正常优化。

固定 Windows x64 MSVC、x86-64 CPU、空额外特性、O2、无 LTO/PGO。Sharpest LLVM 20.1.2，Rust 1.98.1；LLVM 版本和独立 runtime/allocator 仍有差异。实际 Rust 编译器版本输出保存在 summary.json 中，不能假设同等级优化就产生相同机器码。

三个不可覆盖的批次：

- `benchmarks/results/2026-12-24-borrowed-iteration-win-x64`：初次借用遍历实现，仍由后端尝试消除合成索引的检查。
- `benchmarks/results/2026-12-24-borrowed-iteration-bounds-win-x64`：在编译器私有索引上携带范围证明，用户索引检查保留。
- `benchmarks/results/2026-12-24-borrowed-iteration-final-win-x64`：再修正独立 HIR 执行器对嵌套临时 List 来源的保留；原生 .text 与 bounds 批次逐字节相同，编译器源码身份单独保存。

每批 2 个实现 × 3 内核 × 7 个 count（−1、0、1、2、31、257、4096）× 5 个 seed（int.MinValue、−17、0、7、int.MaxValue）= 210 个输出，分别由 C# 探针和独立 Python 整数 oracle 核验；每批保存并复核 57 个源码/产物/输出指纹。反汇编来自同次实际 DLL，未重编译替代；布局、导出 RVA、PE unwind 范围和优化 IR 一并保存。

## 从 Rust 对照发现并修正的成本

初次产物的 mutate 仍有两个合成元素检查失败路径，其中一个保留在 ref 修改循环内；Rust 切片迭代以范围推进。合成索引由编译器初始化/递增、长度快照不可被程序修改，进入循环的条件已保证地址有效。修正只省略该索引的重复检查，保留 Slice 范围与手写索引检查，详见 RFC 0021。

实际 PE .pdata 范围内的导出函数大小如下，包含函数内失败块，**不包含单独 allocator/增长/drop helper**：

| 内核 | 修正前 Sharpest | 最终 Sharpest | Rust |
|---|---:|---:|---:|
| integers | 371 B | 371 B | 425 B |
| mutate | 639 B | 528 B | 376 B |
| nodes | 357 B | 370 B | 495 B |

mutate 减少 111 B，其合成元素检查终止调用消除，仍有容量参数检查；nodes 在移除检查后触发不同代码布局/优化选择，反而增加 13 B。Sharpest 整体 .text 从 1,621 B 到 1,522 B。Rust 的 .text 含 CRT/通用支持代码，不能直接把整个映像差异当作语言体积或内存优势。`inspect-functions.py` 从真实 PE 解析 .pdata 和函数字节 SHA，而非依靠汇编文本标签估算。

双方整数填充均可向量化；Sharpest 的 Point 修改循环在初次产物使用向量 IR，移除重复检查后最终产物转为标量展开。代码缩短也伴随向量化决策变化，不能预设这次改变必定更快，后续计时必须覆盖这一风险。Sharpest 三个导出 alloca 均为零，Rust 为 0/1/1；两侧都保留实际缓冲区分配和元素访存。mutate 的 Sharpest 函数仍比 Rust 大；元素求和的循环展开、向量归约与控制流形状存在差异。代码大小、alloca 数和 SIMD 的出现都不构成速度结论，后续需实际计时定位。

## 内存与安全边界

双方切片/视图句柄大小均为 16 B、align 8，int/Point/Leaf 句柄步长为 4/8/8 B，Leaf 请求 payload 为 4 B；Sharpest 长度为 i32，Rust 长度为 usize，字段 ABI 不相同。视图不产生额外分配。逻辑资源与真实 HeapAlloc/ReAlloc/Free 观察核对 Count 有效前缀、提前退出和临时拥有根存活期；这不包含 allocator 元数据、大小分级、内部重分配峰值、页保留或进程工作集。

新增 44 个共用程序、30 项负例、3 项索引检查与 17 条手写轨迹。轨迹在 O0/O2、真实/必定搬迁分配器共四种模式下执行，备用空间以 0xA5 填充，以发现错误读取/释放容量尾部。完整回归为 3,795 项通过、0 失败/跳过；96 条数组/集合轨迹共执行 384 次。十九个原生示例的最终日志、源码和测试二进制保存到最终批次 verification 目录。

11 套既有内核重新生成的 .text 与既有真实产物逐字节相同：steady 482 B、owned 1,715 B、ref-locals 607 B、borrow-returns 463 B、arrays 694 B、spans 937 B、owned-arrays 860 B、lists 1,639 B、into-array 1,942 B、iteration 1,359 B、reallocation 874 B。新旧 DLL、IR 和构建日志保存在 regression 目录。

历史 Copy struct 约慢 Rust 6.7%、borrowed 约慢 6.5% 等缺口继续保留；本轮没有覆盖或消除这些差距。尚不能声称 Sharpest 总体达到 Rust 的性能/内存目标，也没有新增“比 GC 更快”的验收结论。

## 后续计时补证

初次实现轮结束后，已单独完成 21 进程、5,244,120 个逐项输出的计时。mutate 没有确认因向量化消失发生回退；integers 两个规模仍慢 Rust 约 4.8%/7.2%。五个新降级候选均撤回，正式编译器未改动。本记录保留初次实现轮的原始范围与结果，后续方法、统计、未采用实验和完整限制见 `benchmarks/codegen/2026-12-24-borrowed-iteration-costs.md`。

## 复核

```powershell
.\eng\borrowed-iteration-codegen.ps1 -OutputDirectory benchmarks/results/<new-directory>
py -X utf8 eng/verify-borrowed-iteration-codegen.py benchmarks/results/<new-directory> --save
py -X utf8 benchmarks/results/2026-12-24-borrowed-iteration-final-win-x64/inspect-functions.py
py -X utf8 benchmarks/results/2026-12-24-borrowed-iteration-final-win-x64/verification/verify.py
```
