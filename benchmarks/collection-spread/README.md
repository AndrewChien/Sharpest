# 集合展开批量复制与 Rust 对照

`Kernels.sp` 通过运行时只读输入构造 `List<int> values = [1, ..source, 9]`，再复制到调用者输出。原创 Rust 输入使用 `Vec::with_capacity`、`push` 和 `extend_from_slice` 完成相同有效输入任务。

在仓库根目录运行：

```powershell
./benchmarks/collection-spread/Compare-Codegen.ps1
```

需要 Sharpest 构建依赖、Rust MSVC 工具链、PowerShell 和 Visual Studio C++ x64 工具。脚本构建 Release CLI、Sharpest 导出库、Rust 优化目标文件及可调用库，用 dumpbin 输出反汇编／重定位／符号，再由 `Probe.cs` 对两者运行长度为 0、1、17、129 的固定输入。探针检查返回长度、完整输出和两侧哨兵，不计时。所有过程产物留在 Git 忽略的 `artifacts/collection-spread/`，不依赖历史基准文件。

2026-12-31 本机使用 Sharpest release profile（LLVM 20.1.2，默认 x86-64）与 rustc 1.98.1、opt-level=2、panic=abort、target-cpu=x86-64，实际机器码核对如下：

| 路径 | Sharpest | Rust |
| --- | --- | --- |
| 创建目标 | 一次未清零缓冲区分配，最终长度加二 | Vec 预留长度加二的空间 |
| 首尾普通项 | 直接写入 1 和 9 | 直接写入 1 和 9 |
| 连续来源 | 空输入跳过，否则一次 memcpy | 空输入跳过，否则一次 memcpy |
| 复制到输出 | 一次 memcpy | 一次 memcpy |
| 有效输入的释放 | 释放构造缓冲区 | 释放 Vec 缓冲区 |

新版展开路径没有逐项 Add 的容量检查或增长分支。作为改动证据，本机另保留父提交 `7112a5a` 构建的相同输入：其优化 IR 和机器码仍包含逐项展开循环及条件重分配路径。父版、新版与 Rust 的上述四组固定输入都通过完整输出和哨兵检查；父版产物仅保存在本机 `artifacts/round353/parent/`，复现本脚本不要求它们存在。

Sharpest C 导出还检查缓冲区形状、对齐、地址范围及输入／输出不相交；Rust 入口是 unsafe，调用者需保证指针有效、对齐及输出不相交。两者检查时机、分配器和错误处理也不同。这里只比较有效输入中的构造与复制路径，不把整个函数、目标文件或 DLL 的大小差异当作等价安全契约的结论，也没有吞吐、峰值内存或编译速度计时结论。

降低证明与边界见 [RFC 0137](../../docs/rfcs/0137-collection-bulk-copy.md)，实际测试范围、失败和修正见[进度](../../docs/进度.md)。
