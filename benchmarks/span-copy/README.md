# Span.CopyTo 完整复制任务

任务先构造默认初始化的 UTF-16 数组，调用 `CopyTo` 复制完整输入，再将拥有结果交给不内联的函数逐码元消费和释放。`Loop.sp` 保存相同任务的原先逐元素写法，可由上一版编译器和当前编译器共同编译；`Kernels.sp` 采用新接口。Rust 使用 `vec![0u16; len]`、`copy_from_slice` 和不内联的拥有消费；允许各方优化消除冗余初始化，以实际产物和堆调用为准。

这条完整任务包含目标数组分配，不能据此把 `CopyTo` 本身描述为会分配。接口本身对已有目标视图只读来源并写入目标前缀，不改变长度、不增加拥有存储；资源轨迹另行检查。

从仓库根执行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release --no-build -- build-library benchmarks/span-copy/Kernels.sp --export clone_scan=SpanCopy.Clone --profile release -o artifacts/span-copy/sharpest.dll
rustc benchmarks/span-copy/main.rs --edition=2024 --crate-type=cdylib --crate-name rust --target=x86_64-pc-windows-msvc -C opt-level=2 -C panic=abort -C target-cpu=x86-64 -C codegen-units=1 -o artifacts/span-copy/rust.dll
```

导出 ABI 为 `int clone_scan(const uint16_t* source, int length, int seed)`，输入区域由调用者有效持有且对齐；返回值以 seed 混合每个码元，不做 Unicode 标量解码。计时宿主复用 [Span 独立复制宿主](../span-to-array/host/main.rs)，逐项保存并核对计时返回值，保持输入不变。

本任务只测 CopyTo 成功路径的完整复制成本；TryCopyTo 失败、不写入、合法自复制和测试专用低层重叠适配器由正确性与资源套件覆盖。语义见 [RFC 0063](../../docs/rfcs/0063-span-copy.md)。
