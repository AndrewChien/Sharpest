# 用户泛型的 Rust 正确性与代码生成探针

Sharpest 和 Rust 各使用用户泛型实现 identity、带 NoInlining／inline(never) 的分支选择、swap，以及只读 byte／16位码元视图的 first。导出包装器保持相同 C ABI，宿主按独立期望值逐次检查结果。

```powershell
& eng/check-generic-methods.ps1 -OutputDirectory artifacts/generic-methods-new
py -X utf8 eng/check-build-timings.py artifacts/generic-methods-new/sharpest-o0.json artifacts/generic-methods-new/sharpest-o2.json
```

需要现有 Sharpest Windows x64 工具链、本机 rustc 和 .NET 10.0.10。脚本拒绝覆盖已有输出目录。rustc 使用本机工具链，保存准确版本；opt-level 为0／2，单 codegen-unit、panic=abort、target-cpu=x86-64，不启用 LTO／PGO。Sharpest 使用现有 Dev／Release 管线。锁定的 Rust 版本和本次结果写入 docs 专题，不将“本机版本”当作长期固定基线。

每个 DLL 检查9个 int 边界值的两两组合、固定种子的10,000对 int、完整65,536个 char 值和重复完整 byte 值域，以及空视图。有效 FFI 输入只包含长度0或1；不传负长度或无效的非空指针。每实现171,965次返回检查，四个实现总687,860次；有序返回值以小端 int32 计算 SHA-256。这里只核对返回值，不计时，不将 FFI 或微型函数大小当作总体性能验收。

输出包括实际 DLL／OBJ／LLVM IR、Rust 汇编、工具版本、实例诊断和完整输出摘要。生成产物和报告只存忽略目录。实例报告中的对象字节数含尾部对齐，只覆盖保留的原始独立符号；零可能表示内联／消除，不表示零总代价。Rust 是机器码主对照，本探针不添加 .NET JIT/AOT 作为替代目标。
