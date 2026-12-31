# List.InsertRange 与 Rust 连续插入对照

`Kernels.sp` 以运行时初始容量创建 List，先写入 `[1,2,9]`，再将运行时只读来源插入给定下标，最后复制完整结果到调用者输出。原创 Rust 输入使用 Vec::with_capacity、extend_from_slice、reserve，以及受检查的 ptr::copy／copy_nonoverlapping／set_len 完成相同有效输入任务。Rust 主对照专门处理连续 Copy 元素，采用整批预留与直接后缀搬移。

在仓库根目录运行：

```powershell
./benchmarks/list-insert-range/Compare-Codegen.ps1
```

需要 Sharpest 构建依赖、Rust MSVC 工具链、PowerShell 和 Visual Studio C++ x64 工具。脚本构建 Release CLI、Sharpest 导出库、Rust 优化目标文件及可调用库，再输出 dumpbin 反汇编／重定位／符号。Probe.cs 对两者分别运行来源长度 0、1、17、129，下标 0、1、3，以及初始容量 3／完整所需长度的 24 组固定输入，检查返回长度、完整结果及两侧哨兵，不计时。产物留在 Git 忽略的 `artifacts/list-insert-range/`，不依赖历史批次。

2026-12-31 本机使用 Sharpest release profile（LLVM 20.1.2，默认 x86-64）与 rustc 1.98.1、opt-level=2、panic=abort、target-cpu=x86-64，实际机器码核对如下：

| 路径 | Sharpest | Rust |
| --- | --- | --- |
| 已有容量足够 | 容量比较后绕过增长 | 剩余容量比较后绕过 reserve helper |
| 容量不足 | 整批所需长度，内联增长策略并重分配 | Vec::reserve／RawVec 增长并重新读取地址 |
| 后缀搬移 | 非空后缀一次 memmove | 非空后缀一次 memmove |
| 非空来源写入 | 一次 memcpy | 一次 memcpy |
| 完整结果输出 | Span.CopyTo 为 memmove | copy_nonoverlapping 为 memcpy |
| 清理 | 释放 List 缓冲区 | 释放 Vec 缓冲区 |

插入路径没有逐项 Insert／push 循环，也没有为来源分配临时元素缓冲区；空来源绕过搬移和写入。这里只对照独立连续来源，自身插入的分段复制和扩容安全性由专门的原生短测试检验。

Sharpest 保留 i32 Count 的总长度检查及 C 导出形状、对齐、地址范围和不重叠检查；Rust 包装对长度和输出容量作任务范围限制，unsafe 指针有效性由调用者保证。Rust 内部长度为机器字，两边增长策略、分配器、检查时机及错误处理不同；Sharpest 的最终 Span.CopyTo 还保留通用重叠复制契约。整个函数、对象文件或 DLL 大小不作为等价安全契约比较，没有吞吐、峰值内存或编译速度计时结论。

契约见 [RFC 0139](../../docs/rfcs/0139-list-insert-range.md)，实际短测、候选对照及验证范围见[进度](../../docs/进度.md)。
