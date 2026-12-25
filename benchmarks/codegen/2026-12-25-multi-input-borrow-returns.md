# 多借用输入、固定来源返回：第一阶段

日期：2026-12-25。Rust 是主要生成代码对照。本轮开放辅助借用输入，返回仍必须来自一个输入的固定字段路径；多个候选的动态借用尚未开放。

`benchmarks/borrow-returns/Kernels.sp` 的 scalar 现在调用一个递增辅助 ref 参数并返回第二个 ref 参数的函数；递归 readonly 返回和 owned 的 class 根句柄返回也具有辅助借用输入。Rust 对照使用显式返回生命周期约束到第二个输入。两边保持原有三个递推任务及相同 C ABI。历史归档未改写。

复现入口：

```powershell
./eng/borrow-return-codegen.ps1 -OutputDirectory benchmarks/results/<new-directory>
python eng/verify-borrow-return-codegen.py benchmarks/results/<new-directory> --save
```

本批路径是 `benchmarks/results/2026-12-25-multi-input-borrow-returns-win-x64/`。工具链、目标、CPU 及编译选项保存在 summary.json；使用 Rust 1.98.1、LLVM 20.1.2、x86-64、O2，无 LTO/PGO。验证器独立重算两个实现、三个导出、七种 rounds 与五种 seed 的 210 个输出，并核对 55 项源码/原生产物/输出指纹。

双方三个优化热点均没有 alloca、load/store 或实际分配。Rust owned 仍保留两次空 allocator shim 调用；`llvm.assume` 是 IR intrinsic。Sharpest `.text` 为 463 B，Rust 为 4,104 B，后者包含 CRT/helper，不能把总段大小当成应用内存或部署闭包比较。两边各自与 `2026-12-24-borrow-returns-final-win-x64` 的 `.text` SHA-256 相同，说明本批源码增加辅助输入没有改变这些具体优化产物。

这个结果只覆盖上述内核的输出和代码生成。未测新增能力的运行时间、真实存活堆、进程内存或完整构建成本，历史 Rust 性能差距仍保留。源码语义另外由实际 C# 输出、独立 HIR 资源及 native O0/O2 验证；C# 在这里是兼容行为检查，不替代 Rust 主对照。

最终 Release 门禁于 2026-12-25 重跑通过：锁定依赖还原、solution build（0 警告/错误）、5,732 项测试以及 26 个原生示例均成功。测试 TRX 与完整日志保存在本批 `verification/final-full.trx` 和 `verification/final-full-verify.log`。另行运行代码生成归档验证器，210 个输出、55 项指纹及无残余 storage/allocation 检查通过。此前因页面文件不足而失败的尝试及并发构建锁日志仍保留，最终串行门禁通过。
