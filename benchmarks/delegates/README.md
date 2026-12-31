# 无捕获委托与 Rust 函数指针对照

`Kernels.sp` 由运行时整数选择两个 static 函数之一，再经禁止内联的 Apply 调用该委托。`GenericKernels.sp` 使用用户泛型 Transform<T> 与 Apply<T> 完成相同任务。原创 `rust.rs` 使用 `fn(i32) -> i32` 作为两种 Sharpest 写法的主对照；三者算术均显式采用 i32 回绕。导出只交换两个整数和一个整数结果，不向外暴露回调 ABI。

在仓库根目录运行：

```powershell
./benchmarks/delegates/Compare-Codegen.ps1
```

需要 Sharpest 构建依赖、Rust MSVC 工具链、PowerShell 和 Visual Studio C++ x64 工具。脚本构建 Release CLI、三种 Sharpest 导出库、两种 Rust 优化对象和可调用库；Probe.cs 对各自任务核对 selector 为 0／1／-1、value 为 int.MinValue／-7／0／4／int.MaxValue 的全部 15 组整数结果，不计时。IR、对象、DLL 和 dumpbin 反汇编留在 Git 忽略的 `artifacts/delegates/`，不依赖历史产物。

2026-12-31 本机使用 Sharpest release profile（LLVM 20.1.2，默认 x86-64）与 rustc 1.98.1、opt-level=2、panic=abort、target-cpu=x86-64。实际对象文件显示：

| 路径 | Sharpest 与 Rust 的实际结果 |
| --- | --- |
| Plus／Double | 均为 lea 加 ret，两侧分别使用相同指令字节 |
| Apply | 均为 mov rax,rcx；mov ecx,edx；jmp rax，共 8 字节 |
| 运行时选择入口 | 均为 test、两次地址 lea、cmove、尾跳至 Apply，指令编码及相对重定位形状相同 |
| 分配／释放 | 三个对象均没有堆分配、释放、委托包装或闭包环境符号 |

泛型版本具体化为 Transform<int> 和 Apply<int> 后，有效指令与非泛型版本相同，Apply 也保留 8 字节间接尾调用，没有泛型字典、包装或额外分派层。两种 Sharpest 对象的代码节长度均为 0x49，重定位目标的内部函数编号可不同。

当前 Sharpest 将四个函数放在同一代码节并添加函数对齐填充；Rust 使用分别的 COMDAT 节。因此即使各函数的有效指令序列一致，对象节总大小也不同：本例 Sharpest 为 0x49、Rust 为 0x29，差别是间隔填充。DLL 包含各自不同的链接／运行库组成，不能据此比较完整语言体积。

这里刻意保留真正的间接尾调用以检查委托表示与调用成本。它不是捕获闭包、动态分派或循环吞吐基准，没有运行时间、峰值内存或编译速度结论，也不据此宣布总体 Rust 目标达成。契约见 [RFC 0140](../../docs/rfcs/0140-noncapturing-delegates.md) 与 [RFC 0141](../../docs/rfcs/0141-generic-delegates.md)，失败和修正见[进度](../../docs/进度.md)。

## 目标类型推断的方法组

`InferredKernels.sp` 由运行时selector选择Keep<T>或Zero<T>，两者和Apply<T>均禁止内联，目标Transform<int>使方法组省略类型实参。`inferred.rs` 使用fn(i32)->i32目标从真正的keep<T>／zero<T: Default>函数推断对应类型。selector为零返回输入，否则返回零；两侧分别核对全部15组完整整数结果。

2026-12-31同一工具链的实际对象显示：两侧Keep为mov eax,ecx；ret，Zero为xor eax,eax；ret，各3字节；Apply均为8字节间接尾调用，选择入口均为test、两次地址lea、cmove、尾跳。没有字典、环境、包装分配或额外分派层，代码中的实际形参／返回类型已在编译时确定。

各函数有效指令字节及相对重定位形状一致，代码节总大小仍有差距：Sharpest为0x49即73字节，Rust分离COMDAT合计0x27即39字节，Sharpest函数对齐间隔贡献34字节。该差距未在本项推断实现中修复；不能把有效指令一致说成整体体积相同。契约见 [RFC 0144](../../docs/rfcs/0144-method-group-inference.md)。
