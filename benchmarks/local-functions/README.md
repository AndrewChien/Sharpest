# 局部静态函数与 Rust 局部函数对照

`Kernels.sp` 在导出函数内声明 static Mix，并在运行时给定轮数的循环中调用。原创 `rust.rs` 使用局部 fn mix 完成同一递推；两侧算术均显式采用 i32 回绕。非正轮数直接返回输入，导出只交换两个整数和一个整数结果。

在仓库根目录运行：

```powershell
./benchmarks/local-functions/Compare-Codegen.ps1
```

需要 Sharpest 构建依赖、Rust MSVC 工具链、PowerShell 和 Visual Studio C++ x64 工具。脚本构建 Release CLI、普通／泛型及对应省略默认实参的四个 Sharpest 导出库、两个 Rust 优化对象和可调用库；Probe.cs 分别核对输入为 int.MinValue／-7／0／4／int.MaxValue、轮数为 -1／0／1／7／31 的全部 25 组完整整数结果，不计时。IR、对象、DLL 和 dumpbin 反汇编留在 Git 忽略的 `artifacts/local-functions/`，不依赖历史产物。

2026-12-31 本机使用 Sharpest release profile（LLVM 20.1.2，默认 x86-64）与 rustc 1.98.1、opt-level=2、panic=abort、target-cpu=x86-64，实际对象文件显示：

| 路径 | Sharpest | Rust |
| --- | --- | --- |
| 局部辅助函数 | 内联到导出函数，不保留辅助调用 | 同样内联，不保留辅助调用 |
| 大块循环 | 一次乘法／加法合成八轮递推 | 相同八轮系数与循环结构 |
| 余数循环 | 移位与加法实现乘17，再加3 | 相同运算，部分寄存器选择不同 |
| 非正轮数 | 直接返回输入 | 相同 |
| 代码节 | 0x4F，即79字节，无重定位 | 0x4F，即79字节，无重定位 |
| 分配／环境 | 无堆符号或闭包环境 | 无堆符号或闭包环境 |

两侧有效运算结构一致，部分短分支落点不同：Sharpest 的小正轮数先经过余数非零检查，Rust 直接进入余数循环。余数乘法的移位目标寄存器也不同，因此不能称为逐字节相同。两侧当前均使用独立 COMDAT 代码节；完整对象／DLL 仍包含各自不同元数据与链接内容。

这里允许正常内联，以确认局部函数声明没有强制生成环境或调用间接层；没有测量未内联调用成本、长期吞吐、峰值内存或编译速度。契约见 [RFC 0142](../../docs/rfcs/0142-static-local-functions.md)，失败和修正见[进度](../../docs/进度.md)。

## 局部泛型具体化

`GenericKernels.sp` 让递推结果通过局部 Keep<T> 原样返回，`generic.rs` 使用自己的局部 fn keep<T>。两侧都以 i32／int 实际具体化，算术语义和25组探针保持一致；产物分别为 sharpest-generic 与 rust-generic。

2026-12-31 同一工具链的实际对象显示：两侧的泛型局部辅助函数均完全内联，最终只保留导出函数，没有泛型字典、包装、环境、堆符号或辅助调用。Sharpest 泛型与非泛型内核的有效指令及代码节校验和一致；Rust 两种内核也一致，四者代码节均为79字节、无重定位。Sharpest 与 Rust 之间仍保留上表说明的短分支和移位寄存器差别，完整对象／DLL不据此等同。

这个可内联的恒等函数探针检查具体化是否引入强制运行时负担，没有测量不可内联泛型调用、大量具体化的编译成本或完整程序内存。语言契约见 [RFC 0143](../../docs/rfcs/0143-generic-local-functions.md)。

## 可选参数的编译期展开

`OptionalKernels.sp` 省略Mix的multiplier=17和offset=3，`GenericOptionalKernels.sp` 省略Keep<T>的useInput=true与受约束default(T)。它们复用同一递推和Rust主对照，不增加任务或采样时间。脚本分别生成sharpest-optional与sharpest-generic-optional；六个库各核对25组完整结果。

当前本机四个Sharpest对象均500字节且逐字节相同，代码节均79字节、无重定位；两个Rust对象代码也各79字节，保留前述指令差别。四个Sharpest最终DLL代码区均79字节、文件2048字节、PE SizeOfImage12288；两个Rust默认cdylib的对应值为3544、9216和24576，包含不同链接／运行库组成，不能作为完整程序内存对比。默认值、泛型局部函数和直接显式算法在本内核中没有新增代码或分配层；不据此声称所有可选参数代码与Rust逐字节相同或运行更快。语言契约见 [RFC 0147](../../docs/rfcs/0147-local-function-optional-arguments.md)，实际批次与限制见[进度](../../docs/进度.md)。
