# Span 复制为独立拥有数组

本任务调用真实 `Utf16String.FromChars`，复制全部 UTF-16 输入，将拥有结果传给不内联的消费函数，读取每个码元后释放。消费函数返回以运行期 seed 混合的校验和；NUL、全部码元位模式和未配对代理项均按 `u16/char` 处理，不做 Unicode 标量解码。

Rust 使用 `input.to_vec().into_boxed_slice()` 和不内联的拥有参数消费函数。父版使用同一任务源码与原来的逐码元复制库；当前编译器另编译原库，以检查未采用新接口的代码生成是否保持一致。主要代码质量与运行成本对齐 Rust，父版用于报告采用成本。

`Kernels.sp` 依赖 `lib/Sharpest.Text/Utf16String.sp`。从仓库根执行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release --no-build -- build-library lib/Sharpest.Text/Utf16String.sp benchmarks/span-to-array/Kernels.sp --export clone_scan=SpanClone.Clone --profile release -o artifacts/span-to-array/sharpest.dll
rustc benchmarks/span-to-array/main.rs --edition=2024 --crate-type=cdylib --crate-name rust --target=x86_64-pc-windows-msvc -C opt-level=2 -C panic=abort -C target-cpu=x86-64 -C codegen-units=1 -o artifacts/span-to-array/rust.dll
```

导出 ABI 为 `int clone_scan(const uint16_t* source, int length, int seed)`。调用者提供有效且对齐的只读区域；输入由宿主持有，函数内部创建并释放独立复制。该 ABI 不导出拥有数组，也不允许调用者保留内部指针。

原生测量宿主从实际 DLL 加载导出，在每个独立进程内交替测量父版、当前版和 Rust。每批预分配返回值数组，在计时范围内调用目标并保存每次返回值，计时后验证全部结果和未改变的输入。校准、预热、宿主／DLL 启动、输出分配／验证／序列化均在计时范围之外。统计必须以进程为单位，并保留空项、单项回退、实际工具和环境限制。

语义契约见 [RFC 0062](../../docs/rfcs/0062-span-to-array.md)，本机实验与原始证据从 [docs 导航](../../docs/README.md)进入。此任务不代表完整 CSV、GC 对照、跨主机或进程内存验收。
