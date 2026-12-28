# 用户方法具名实参与 Rust 原生代码对照

`Named.sp` 使用乱序具名调用，`Positional.sp` 用显式临时值和位置参数表示同一程序，`main.rs` 为主要原生对照。三者导出相同的三个标量 C ABI 函数：带副作用求值顺序、泛型条件选择和泛型 ref 交换。Rust 明确使用 wrapping 算术，对齐现有 Sharpest int 行为。

先构建当前编译器，再输出到新目录；不依赖历史归档：

```powershell
dotnet build Sharpest.sln -c Release
py -B -X utf8 benchmarks/named-arguments/probe.py prepare src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll artifacts/named-argument-probe
py -B -X utf8 benchmarks/named-arguments/probe.py verify artifacts/named-argument-probe
py -B -O -X utf8 artifacts/named-argument-probe/source/probe.py verify artifacts/named-argument-probe
```

需要 Windows x64、项目指定 .NET／LLVM、Rust MSVC 工具链、rustup 和 Visual Studio C++ 工具。入口通过 `rustup which rustc` 定位实际编译器。O0/O2 各构建三库，对每个导出运行边界笛卡尔积与固定种子随机输入，逐次核对完整32位返回值。verify 先验证冻结库存，再真实加载全部 DLL 复核，不仅验证保存的报告。

保留源码、CLI 依赖指纹、目标／工具版本、同次 IR／对象／DLL／汇编、PE 导入导出和反汇编。编译器指纹在各次 Sharpest 构建前后核对。O2 的两个 Sharpest DLL 要求整个原始 `.text` 节字节相同，包含节对齐；DLL 完整字节允许因导出目录／链接信息等不同而不同。Rust 直接与实际导出的函数体比较，完整 DLL 还可能含 CRT 代码，不能把整个节大小差异当作函数优劣。

固定 x86-64 CPU，双方显式禁用 SSE3／SSSE3／SSE4.1／SSE4.2／AVX／AVX2／BMI1／BMI2，保留 LLVM 版本差异。此探针没有计时、堆观测或进程内存测量；拥有值资源轨迹由编译器测试覆盖。代码相同、较小或指令相似均不作为整个语言达到 Rust 目标的证明。原始结果留本机忽略目录，批次观察记录于 docs。
