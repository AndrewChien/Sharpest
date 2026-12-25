# 只读记录的 Rust 生成代码对照

`Kernels.sp` 使用 Copy `readonly record struct`，`main.rs` 使用 `#[repr(C)]` 的 Copy/Clone/PartialEq/Eq 值结构。布尔字段只由有效 bool 构造；不把任意字节转换为 Rust bool。`record_step` 包含位置构造、属性读取、with 和解构，`record_equal` 比较全部字段；两者通过整数 C ABI 公开相同任务。

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- build-library benchmarks/records/Kernels.sp --export record_step=RecordKernels.Step --export record_equal=RecordKernels.Equal --profile release -o artifacts/records/sharpest.dll
rustc benchmarks/records/main.rs --crate-type=cdylib --edition=2024 -C opt-level=2 -C panic=abort -C codegen-units=1 -C target-cpu=x86-64 --emit=link,llvm-ir,asm -o artifacts/records/rust.dll
pwsh -NoProfile -File eng/inspect-codegen.ps1 -NativeDirectory artifacts/records
```

开发态使用 `--profile dev` / `-C opt-level=0`，并选择新的输出目录。Rust 额外的 `record_layout` 导出读取 size、align 和字段偏移；Sharpest 的布局命令需要入口，可在临时副本附加 `static class Program { static int Main()=>0; }`。

本轮实际产物、O0/O2 输出、独立整数 oracle、PE 导出及反汇编保存于 `benchmarks/results/2026-12-25-records-win-x64/`，核验入口为其中的 `verify.py`。运行细节、保留失败和限制见[只读记录与 CSV 原始模型](../../docs/2026-12-25-只读记录与CSV原始模型.md)。

这里检查局部表示和生成代码，不将机器码长度当作耗时、进程内存或完整语言的验收结果。Rust 使用 repr(C) 显式固定字段次序；该对照不声称任意 Rust 默认 struct 或空类型都采用相同表示。
