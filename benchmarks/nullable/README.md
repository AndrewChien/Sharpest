# 可空值的 Rust 主对照

`Kernels.sp` 使用 `int?` 与可空的五字段错误记录，`main.rs` 使用 `Option<i32>` / `Option<ParseError>`。`nullable_select` 从可空整数选择回退值；`nullable_error` 从可空结构化错误提取各字段。整数 C ABI 的输入和可见结果相同，均保留全部 int 位模式。

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- build-library benchmarks/nullable/Kernels.sp --export nullable_select=NullableKernels.Select --export nullable_error=NullableKernels.Error --profile release -o artifacts/nullable/sharpest.dll
rustc benchmarks/nullable/main.rs --crate-type=cdylib --edition=2024 -C opt-level=2 -C panic=abort -C codegen-units=1 -C target-cpu=x86-64 --emit=link,llvm-ir,asm -o artifacts/nullable/rust.dll
pwsh -NoProfile -File eng/inspect-codegen.ps1 -NativeDirectory artifacts/nullable
```

开发态改用 `--profile dev` 与 `-C opt-level=0`，保存到新的目录。Rust 额外的 `nullable_layout` 导出返回 Option<i32>、Option<bool>、Option<ParseError> 的大小与对齐；Sharpest 布局命令通过临时附加 Main 运行，正式输入保持不变。

实际证据在 `benchmarks/results/2026-12-25-nullable-win-x64/`；包括 O0/O2 两方的 3,136 行输出、独立整数 oracle、实际 DLL、IR、工具版本、布局与反汇编。发布态的两个实际函数分别为 9/19 B，与 Rust 指令字节一致。该观察不代替运行时间、实际存活内存或构建成本的测量。

语言边界见 [RFC 0048](../../docs/rfcs/0048-nullable-values.md)，本轮完整回归、保留失败和 CSV 适配说明见[可空值与 CSV 结构化错误](../../docs/2026-12-25-可空值与CSV结构化错误.md)。
