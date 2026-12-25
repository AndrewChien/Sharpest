# CSV 选项的 Rust 主对照

直接编译 `modules/TinyCsvParser/CsvOptions.sp`，观察静态预设 getter、遗漏可选位置参数和显式命名可空参数是否消除为普通值操作。Rust 使用相同五字段，UTF-16 码元采用 u16 与 Option<u16>；不能用仅表示 Unicode 标量的 Rust char 缩小有效域。

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- build-library modules/TinyCsvParser/CsvOptions.sp benchmarks/csv-options/Kernels.sp --export options_preset=OptionKernels.Preset --export options_omitted=OptionKernels.Omitted --export options_explicit=OptionKernels.Explicit --profile release -o artifacts/csv-options/sharpest.dll
rustc benchmarks/csv-options/main.rs --crate-type=cdylib --edition=2024 -C opt-level=2 -C panic=abort -C codegen-units=1 -C target-cpu=x86-64 --emit=link,llvm-ir,asm -o artifacts/csv-options/rust.dll
```

对每个导出分别逐字段检查 Delimiter、QuoteChar、EscapeChar、SkipHeader、CommentCharacter 状态与负载，并检查越界选择器。包含整数截断、负数、孤立代理项和可空边界。两种默认布局仅通过整数 C ABI 调用，不共享结构体 ABI。

实际 DLL、IR、反汇编、布局及完整输出保存于新的结果档案。这里只测正确性与代码生成；不据短代码或无分配路径推断完整运行速度、进程内存和编译成本。
