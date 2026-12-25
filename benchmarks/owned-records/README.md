# 拥有记录的 Rust 主对照

Sharpest readonly record struct 与 Rust 含 String 的 struct 执行相同整数入口：空文本记录读取、拥有消息构造/格式化、只读相等、完整 UTF-8 字节哈希。Rust 使用派生 PartialEq 与标准 Display/ToString；哈希显式实现同一确定性契约，不能拿 Rust 默认映射哈希的不同语义作比较。

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- build-library benchmarks/owned-records/Kernels.sp --export record_value=OwnedRecordKernels.Value --export record_format=OwnedRecordKernels.Format --export record_equal=OwnedRecordKernels.Equal --export record_hash=OwnedRecordKernels.Hash --profile release -o artifacts/owned-records/sharpest.dll
rustc benchmarks/owned-records/main.rs --crate-type=cdylib --edition=2024 -C opt-level=2 -C panic=abort -C codegen-units=1 -C target-cpu=x86-64 --emit=link,llvm-ir,asm -o artifacts/owned-records/rust.dll
pwsh -NoProfile -File eng/inspect-codegen.ps1 -NativeDirectory artifacts/owned-records
```

开发态使用 `--profile dev` 与 Rust `opt-level=0`，写入新目录。format 入口在 index<0 时返回长度，其他输入返回对应字节；逐字节调用会重新构造结果，只能用于内容检查，不能作为速度测量。value/equal/hash 返回的整数分别核对独立预期。

实际 DLL、IR、反汇编、布局与结果保存于 `benchmarks/results/2026-12-26-owning-records-win-x64/`。Rust 默认 struct 布局与 Sharpest 声明顺序布局分别观察，双方 C ABI 导出仅传整数，不将记录布局作为共享 ABI。运行时间、进程内存和构建成本分别验收；句柄、导出范围与堆请求都不能替代总体结论。
