# 常量只读表与 Rust 生成代码对照

两个原创输入通过运行时整数索引读取 `[1, 3, 4, 9]`。`Kernels.sp` 使用可返回的 ReadOnlySpan 集合表达式，`rust.rs` 使用静态切片；均保留越界检查。该目录用于很短的代码生成核对，不运行计时校准。

在仓库根目录运行：

```powershell
./benchmarks/static-readonly-span/Compare-Codegen.ps1
```

需要本机 Sharpest 构建依赖、Rust MSVC 工具链及 Visual Studio C++ x64 工具。脚本构建 Release CLI、Sharpest 导出库与 Rust 优化目标文件，使用 MSVC dumpbin 生成反汇编、重定位和符号记录。所有产物位于被 Git 忽略的 `artifacts/static-readonly-span/`；不依赖任何历史基准归档。

2026-12-31 本机核对使用 Sharpest release profile（LLVM 20.1.2，默认 x86-64）及 rustc 1.98.1、opt-level=2、panic=abort、target-cpu=x86-64：

| 核对项 | Sharpest | Rust |
| --- | --- | --- |
| 有效索引正常路径 | 无符号边界分支、静态地址、一次缩放索引读取 | 无符号边界分支、静态地址、一次缩放索引读取 |
| 表内容 | 16 字节只读区 | 相同的 16 字节只读区 |
| 元素缓冲区 | 无运行时栈初始化、复制或堆分配 | 无运行时栈初始化、复制或堆分配 |
| ABI 栈帧 | sub/add rsp, 0x28 | sub/add rsp, 0x28 |
| 正常路径寄存器准备 | mov eax, ecx，读取 [rcx+rax*4] | movsxd rcx, ecx，读取 [rax+rcx*4] |
| 越界路径 | ExitProcess(70) | Rust panic_bounds_check，abort 策略 |

Sharpest 正常路径使用 `cmp ecx,4; jae`，Rust 使用等价的 `cmp ecx,3; ja`，均覆盖负数和超上界索引。两者的错误处理、附加元数据和运行时不同，不能把整个目标文件或链接后库的大小当作等价功能的体积结论。这里也没有吞吐、峰值内存、启动或编译速度的计时结论。

静态化的语义、回退和返回边界见 [RFC 0136](../../docs/rfcs/0136-static-readonly-span-data.md)，本轮验证记录见[进度](../../docs/进度.md)。
