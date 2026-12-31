# 局部静态函数与 Rust 局部函数对照

`Kernels.sp` 在导出函数内声明 static Mix，并在运行时给定轮数的循环中调用。原创 `rust.rs` 使用局部 fn mix 完成同一递推；两侧算术均显式采用 i32 回绕。非正轮数直接返回输入，导出只交换两个整数和一个整数结果。

在仓库根目录运行：

```powershell
./benchmarks/local-functions/Compare-Codegen.ps1
```

需要 Sharpest 构建依赖、Rust MSVC 工具链、PowerShell 和 Visual Studio C++ x64 工具。脚本构建 Release CLI、Sharpest 导出库、Rust 优化对象和可调用库；Probe.cs 分别核对输入为 int.MinValue／-7／0／4／int.MaxValue、轮数为 -1／0／1／7／31 的全部 25 组完整整数结果，不计时。IR、对象、DLL 和 dumpbin 反汇编留在 Git 忽略的 `artifacts/local-functions/`，不依赖历史产物。

2026-12-31 本机使用 Sharpest release profile（LLVM 20.1.2，默认 x86-64）与 rustc 1.98.1、opt-level=2、panic=abort、target-cpu=x86-64，实际对象文件显示：

| 路径 | Sharpest | Rust |
| --- | --- | --- |
| 局部辅助函数 | 内联到导出函数，不保留辅助调用 | 同样内联，不保留辅助调用 |
| 大块循环 | 一次乘法／加法合成八轮递推 | 相同八轮系数与循环结构 |
| 余数循环 | 移位与加法实现乘17，再加3 | 相同运算，部分寄存器选择不同 |
| 非正轮数 | 直接返回输入 | 相同 |
| 代码节 | 0x4F，即79字节，无重定位 | 0x4F，即79字节，无重定位 |
| 分配／环境 | 无堆符号或闭包环境 | 无堆符号或闭包环境 |

两侧有效运算结构一致，部分短分支落点不同：Sharpest 的小正轮数先经过余数非零检查，Rust 直接进入余数循环。余数乘法的移位目标寄存器也不同，因此不能称为逐字节相同。Rust 使用 COMDAT 节，Sharpest 使用普通代码节；完整对象／DLL 仍包含各自不同元数据与链接内容。

这里允许正常内联，以确认局部函数声明没有强制生成环境或调用间接层；没有测量未内联调用成本、长期吞吐、峰值内存或编译速度。契约见 [RFC 0142](../../docs/rfcs/0142-static-local-functions.md)，失败和修正见[进度](../../docs/进度.md)。
