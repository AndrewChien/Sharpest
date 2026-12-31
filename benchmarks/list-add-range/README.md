# List.AddRange 与 Rust 批次追加对照

`Kernels.sp` 从运行时参数取得初始容量和只读整数视图，连续两次 AddRange，再将完整结果复制到调用者输出。原创 Rust 输入使用 Vec::with_capacity 和两次 extend_from_slice 完成相同有效输入任务。

在仓库根目录运行：

```powershell
./benchmarks/list-add-range/Compare-Codegen.ps1
```

需要 Sharpest 构建依赖、Rust MSVC 工具链、PowerShell 和 Visual Studio C++ x64 工具。脚本构建 Release CLI、Sharpest 导出库、Rust 优化目标文件及可调用库，再输出 dumpbin 反汇编／重定位／符号。Probe.cs 对两者分别运行长度 0、1、17、129 和初始容量 0／两倍长度的八组固定输入，检查返回长度、完整两批结果及两侧哨兵，不计时。所有过程产物留在 Git 忽略的 `artifacts/list-add-range/`，不依赖历史批次。

2026-12-31 本机使用 Sharpest release profile（LLVM 20.1.2，默认 x86-64）与 rustc 1.98.1、opt-level=2、panic=abort、target-cpu=x86-64，实际机器码核对如下：

| 路径 | Sharpest | Rust |
| --- | --- | --- |
| 已有容量足够 | 每批一次容量判断，绕过增长路径 | 每批判断剩余空间，绕过 reserve helper |
| 容量不足 | 按完整所需长度增长，容量逻辑内联到导出函数 | 调用 RawVec reserve／finish_grow helper |
| 非空批次复制 | 每次 AddRange 一次 memcpy | 每次 extend_from_slice 一次 memcpy |
| 最终输出 | 既有 Span.CopyTo 路径为 memmove | copy_nonoverlapping 为 memcpy |
| 释放 | 释放 List 缓冲区 | 释放 Vec 缓冲区 |

追加路径均没有逐元素 Add 或 push 的容量检查循环。Sharpest 保留 i32 Count 的溢出检查和饱和增长；Rust 的 Vec 内部使用机器字长度，包装入口另限制到本任务的 i32 范围。空来源跳过追加复制；Rust 包装的零字节输出复制仍要求对齐且非空的有效指针，本探针满足该前提。

Sharpest C 导出还检查缓冲区形状、对齐、地址范围及输入／输出不相交；Rust 入口是 unsafe，相关指针有效性由调用者保证。分配器、检查时机、长度表示和错误处理不同；Sharpest 的最终 Span.CopyTo 也保留允许重叠的通用复制契约。这里核对有效输入中的批次追加结构和输出正确性，不把整个函数、目标文件或 DLL 大小当成等价契约比较，没有吞吐、峰值内存或编译速度计时结论。

自身追加的扩容安全性由专门的短测试检验，以上 Rust 对照只覆盖独立连续来源。契约见 [RFC 0138](../../docs/rfcs/0138-list-add-range.md)，实际测试范围、失败和修正见[进度](../../docs/进度.md)。
