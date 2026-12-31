# switch 借用返回与 Rust match 对照

Kernels.sp 的 Select 从三个 ReadOnlySpan 输入中返回一个，调用方提供三个静态只读整数表，按运行时 key 选择后读取 index。原创 rust.rs 用带相同借用寿命的切片函数与 match 完成同一任务；两侧使用相同表内容、符号整数分支和越界返回 -1 规则。

在仓库根目录运行：

```powershell
./benchmarks/switch-views/Compare-Codegen.ps1
```

需要 Sharpest 构建依赖、Rust MSVC 工具链、PowerShell 和 Visual Studio C++ x64 工具。脚本构建 Release CLI、Sharpest 导出库、Rust 优化对象和导出库；Probe.cs 分别核对 key 为 int.MinValue／-1／0／1／int.MaxValue，index 为 int.MinValue／-1／0／1／2／3／4／int.MaxValue 的全部 40 组完整 int32 结果，不运行计时采样。

原始 IR、COFF、DLL 和 dumpbin 头／重定位／符号／反汇编留在忽略的 artifacts/switch-views/，普通源码构建及测试不依赖这些历史产物。Rust 始终是生成代码主对照，C# 仅用于共享源码的语义检查。

2026-12-31 本机 Sharpest release profile（LLVM 20.1.2、默认 x86-64）与 rustc 1.98.1（opt-level=2、panic=abort、target-cpu=x86-64）的实际优化对象中，两侧导出函数均为 47 字节，重定位前代码字节一致。各有三个 16 字节静态只读 COMDAT 数据节，内容相同；三处 REL32 分别指向对应整数表。代码用一次无符号索引检查、两个条件移动和一次整数加载完成选择读取，没有辅助调用、堆符号或动态借用元数据。

Sharpest 代码节要求 32 字节对齐，Rust 为 16 字节；符号、字符串表与链接内容也不同，完整对象和最终库不能称为逐字节相同。这个可内联的静态数据探针说明所检借用选择与返回没有增加运行时表示成本；没有测量未内联调用、吞吐、峰值内存、GC 对照或编译速度，不外推全语言的性能目标。语言契约见 [RFC 0148](../../docs/rfcs/0148-switch-borrowed-results.md)，实际批次与限制见[进度](../../docs/进度.md)。
