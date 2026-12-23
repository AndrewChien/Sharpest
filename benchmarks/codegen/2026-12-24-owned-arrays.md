# 拥有型数组元素：直接对齐 Rust Box 数组

日期：2026-12-24。主参照为 Rust。本轮接通完整初始化的唯一 class/拥有 struct 数组、相应视图与递归释放，并由实际 Rust 产物定位和修复只读数组调用中的临时句柄。没有新的耗时或进程内存测量，完整性能、内存及发布体积尚未验收。

## 配置与证据

主要结果为 `benchmarks/results/2026-12-24-owned-arrays-parts-win-x64`。修复前的有效代码生成批次为 `2026-12-24-owned-arrays-final-win-x64`；目录名中的 final 是该次实验名，最新实现以 parts 批次为准。更早的 `2026-12-24-owned-arrays-win-x64` 因布局探针遗漏 Main 而中止，失败日志及当时产物另存，不作为输出验收批次。

新建批次使用全新目录：

```powershell
pwsh -NoProfile -File eng/owned-array-codegen.ps1 -OutputDirectory benchmarks/results/my-owned-arrays-run
py eng/verify-owned-array-codegen.py benchmarks/results/my-owned-arrays-run --save
```

复核已有证据无需重编：

```powershell
py eng/verify-owned-array-codegen.py benchmarks/results/2026-12-24-owned-arrays-final-win-x64
py eng/verify-owned-array-codegen.py benchmarks/results/2026-12-24-owned-arrays-parts-win-x64
py benchmarks/results/2026-12-24-owned-arrays-parts-win-x64/inspect-functions.py
py benchmarks/results/2026-12-24-owned-arrays-parts-win-x64/inspect-improvement.py
py benchmarks/results/2026-12-24-owned-arrays-parts-win-x64/verification/verify.py
```

双方目标均为 Windows x64/x86-64。Sharpest 使用 LLVM 20.1.2/default<O2>/目标机器 Default（2）；Rust 为 1.98.1/LLVM 22.1.8、edition 2024、opt-level=2、panic=abort，无 LTO/PGO。输入/输出为 int 的 C ABI，数组和视图不暴露为外部 ABI。保留各自默认分配器和边界检查，允许正常内联、特化和分配消除；没有单边关闭检查。

inspect-improvement.py 另独立核对修复前后各导出的实际分配点、payload 大小、alloca 数和递归 helper 变化。两个有效批次各保存 57 项源码/产物 SHA-256。Rust DLL、IR 和汇编由同次 rustc 调用生成；双方实际 DLL、Sharpest 输入/优化 IR、dumpbin 反汇编和布局输出均保存。独立 Python 任意精度 oracle 核对两个实现、两个内核、七个轮数和五个 seed，每批 140 个输出，包括负/零轮数、int 边界和 4096 轮。

## 任务与内存表示

nodes 每轮构造三个 Leaf 的拥有数组，再用 ref 替换中间元素并返回旧值，经深度 3 的递归只读函数读取数组，累计结果后清理旧值、数组元素和缓冲区。Rust 使用 `Box<[Box<Leaf>]>` 与 `mem::replace`。

entries 每轮构造两个内嵌 Entry，每个包含两个 Leaf 和 int Tag；替换第二项的 Left，递归读取后清理。Rust 对应 `Box<[Entry]>`，Entry 使用 repr(C)。两边算法、字段、递归及位掩码相同。独立 oracle 逐层计算递归系数，不调用原生内核实现。

| 项目 | Sharpest | Rust |
| --- | --- | --- |
| 拥有数组句柄 | 16 B、align 8，i32 长度 | Box 切片 16 B、align 8，usize 长度 |
| Leaf 元素句柄 / payload | 8 B / 4 B | 8 B / 4 B |
| Entry 内嵌步长 / 对齐 | 24 B / 8 | 24 B / 8 |
| Entry 字段偏移 | 0/8/16 | 0/8/16 |
| nodes 每轮保留分配 | 24 B 缓冲区 + 四个 4 B Leaf | 相同 |
| entries 每轮保留分配 | 48 B 缓冲区 + 五个 4 B Leaf | 相同 |

Entry 本身不单独装箱。nodes/entries 每轮逻辑分配 payload 分别为 40/68 B，包含被替换后仍保留的旧 Leaf；不含 allocator 元数据、粒度、宿主、映像或工作集。这里只核对布局与优化产物中保留的分配点，没有测出真实进程内存，更没有据此证明完整内存目标达标。

## Rust 对照发现的内部 ABI 差距

修复前，Sharpest 把 `in T[]` 作为句柄地址传给递归函数，两个导出都保留一个句柄 alloca、两条句柄存储和被调函数的句柄间接读取。Rust 直接传切片的数据地址和长度，不需要这个临时句柄。

现在，内部不从该输入返回借用的 in 数组参数拆成数据指针和 i32 长度。正常权限与公开所有权签名保持原样；若返回来源来自该输入，则保守保留调用者句柄位置协议，避免返回临时槽地址。输入 IR 仍可重建局部句柄，优化后消除。

| 导出 / 项目 | Sharpest 修复前 | Sharpest 修复后 | Rust |
| --- | --- | --- | --- |
| nodes 的 alloca | 1 | 0 | 0 |
| entries 的 alloca | 1 | 0 | 0 |
| nodes 的优化 IR store | 10 | 8 | 8 |
| entries 的优化 IR store | 14 | 12 | 12 |
| nodes 的实际函数字节 | 285 | 253 | 433 |
| entries 的实际函数字节 | 349 | 332 | 551 |

实际函数范围取自 DLL 的 PE `.pdata` 半开区间，包括函数内部失败分支，不含对齐填充或独立 helper：修复后 nodes 为 RVA 1110–120D，entries 为 1210–135C；Rust 分别为 13A0–1551、1170–1397。两批 Rust 整个 `.text` 与相应导出机器码相同，DLL 映像指纹可因构建元数据不同而不同。`inspect-functions.py` 独立检查范围与机器码指纹。

双方仍有明显优化差异。Sharpest 递归只读 helper 的长度已特化成常量，消除对应边界检查与重复递归调用；Rust 的 reader 仍携带 usize 长度，保留边界失败 helper 和源码中的两次递归调用。双方根导出均保留每轮五/六次真实分配与释放，Rust 另有空 allocator shim 和分配失败处理。Sharpest 热点的静态 load 数仍多于 Rust；静态指令数不能直接换算成运行耗时。

Sharpest 整个 `.text` 从 1021 B 降至 860 B；Rust 为 82392 B，包含更完整运行库、独立 helper 与失败报告路径。未统一部署功能，不能据此宣布应用体积胜出。没有为本轮采样计时，因此不从函数字节、调用次数或静态访存数推断显著加速。

## 语义与资源验证

RFC 0016 规定完整元素初始化、按值移动和替换、非 Copy 索引移出限制、正常返回恢复输入的 ref 契约及元素递归清理。39 个共用源码案例经过实际 C#、HIR、native O0/O2 四条路径，另有 24 项初始化/权限/函数契约/布局/边界/ABI 检查和四类区间回归。

两项数组/视图资源观察测试现在各运行二十四条手写轨迹，包括新增八条拥有元素轨迹。逐项核对真实 HeapAlloc/HeapFree、元素替换/返回旧值、嵌套拥有字段、空数组、视图及递归树清理，并对照独立 HIR 的累计/峰值 payload。观察版会阻碍分配消除，不能把其事件数直接视为普通优化产物的进程堆测量。

首轮专项 155 项中 68 个原生测试失败：非 Copy 元素赋值误走整个根句柄移动，导致可写视图被错误释放。修复 LowerAssignment 的 ElementDepth 分支后，155 项重跑通过；补充资源/边界后 259 项通过。ABI 修改前的完整测试为 2989 项通过，该阶段示例执行时 CLI 已更新，因此该记录仅作中间证据。一次测试构建误用了项目不存在的 WindowsFact，修正为既有 WindowsTheory；ABI 修改后的 325 项专项全部通过。

最终完整 Release 回归为 **3007 项通过、零失败/跳过，十五个原生示例通过**。verification/ 保存受测源、工程与锁文件、最终日志/TRX、测试 DLL、示例和逐项指纹；25 项编译器文件与 parts 代码生成批次一致，CLI 与测试目录所用 Compiler/Ownership DLL 相同。中间日志及 TRX 在 verification-attempt/，不混入最终通过计数。

regression/ 用本轮编译器重编六套既有内核，整个 Sharpest `.text` 分别为 steady 482 B、owned 1715 B、ref-locals 607 B、borrow-returns 463 B、arrays 694 B、spans 937 B，均与各自历史产物逐字节相同。这里没有新的历史计时结论；Copy struct 约慢 Rust 6.7%、borrowed 多进程约慢 6.5% 的结果继续保留。

## 剩余范围

非空拥有元素目前需要完整初始化列表，运行时长度的工厂/逐项构造及可恢复失败前缀清理尚未接通；不能用 `new Leaf[n]` 暴露未初始化元素。直接索引按值移出非 Copy 元素及拥有字段仍拒绝，通过恢复有效值的 ref 函数替换。多维/嵌套数组、消费迭代、用户构造析构、泛型集合、跨包寿命元数据和完整借用健全性评审仍待完成。这些限制不缩减最终设计范围，也不代表完整 Rust 或 .NET 补充验收通过。
