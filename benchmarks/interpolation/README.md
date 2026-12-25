# 插值的 Rust 主对照

`Kernels.sp` 使用 Sharpest 基础插值，`main.rs` 使用 Rust `format!`。`interpolate` 生成包含 int、char、bool、非 ASCII 字面量和 NUL 的完整消息；index 为负时返回长度，否则返回对应字节。调用方检查全部字节，不用校验和掩盖差异。两侧均允许正常优化，布尔文本显式使用 C# 的 True/False 拼写。

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- build-library benchmarks/interpolation/Kernels.sp --export interpolate=InterpolationKernels.Render --export interpolation_empty=InterpolationKernels.Empty --export interpolation_literal=InterpolationKernels.Literal --profile release -o artifacts/interpolation/sharpest.dll
rustc benchmarks/interpolation/main.rs --crate-type=cdylib --edition=2024 -C opt-level=2 -C panic=abort -C codegen-units=1 -C target-cpu=x86-64 --emit=link,llvm-ir,asm -o artifacts/interpolation/rust.dll
pwsh -NoProfile -File eng/inspect-codegen.ps1 -NativeDirectory artifacts/interpolation
```

开发态分别改为 `--profile dev` 与 `opt-level=0`，写入新的目录。实际结果保存于 `benchmarks/results/2026-12-25-interpolation-win-x64/`，包括完整内容、源码、DLL、IR、工具链和实际 DLL 反汇编。该探针每次取字节都会重新执行生成函数，属于内容检查，不能当作运行时间基准。

同一批 DLL 的 heap 子目录保存 32 次 Windows HeapAlloc/HeapReAlloc/HeapFree 调用观察，包括六种消息输入与空/静态结果。Sharpest 非空每次精确一次分配；Rust 初始 28 B，部分输入扩到 56 B；两方均全部释放。此观察只计本模块导入的 Windows heap 请求，不表示完整 allocator/进程内存，也不支持运行速度结论。

`interpolation_empty` 检查动态空字符串插值；`interpolation_literal` 检查纯文字与转义括号。Sharpest 的生成路径按结果长度分配一次，不为各孔单独构造拥有字符串；Rust 的实际策略由其标准库与优化器决定，不人为替换基线实现。句柄布局和局部代码生成不能代替 allocator、进程内存或完整性能验收。

字符输入限定为 UTF-16 非代理码元；代理项失败在独立测试中检查，不做静默替换。完整语义和范围见 [RFC 0049](../../docs/rfcs/0049-string-interpolation.md)。
