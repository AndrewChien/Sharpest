# Fastenshtein UTF-16 迁移验证

主对照为 Rust `u16` 编辑距离实现；C# 执行固定提交的原始上游静态源码，用来验证迁移语义。Rust 的 `char` 不代表 UTF-16 码元，不能直接替代。

先构建 Release 编译器并运行专项测试：

```powershell
dotnet build Sharpest.sln -c Release
dotnet test tests/Sharpest.Compiler.Tests -c Release --no-build --no-restore --filter "FullyQualifiedName~CharTests|FullyQualifiedName~CharExportTests|FullyQualifiedName~FastenshteinTests" --logger "trx;LogFileName=char-module-final.trx" > artifacts/char-module-final.log 2>&1
dotnet restore benchmarks/fastenshtein/host --locked-mode
dotnet restore examples/fastenshtein/host --locked-mode
py -X utf8 eng/fastenshtein.py artifacts/my-fastenshtein-run
py -X utf8 eng/verify-fastenshtein.py artifacts/my-fastenshtein-run --worktree --damage-checks
py -X utf8 -O eng/verify-fastenshtein.py artifacts/my-fastenshtein-run --worktree --damage-checks
```

输出目录必须尚不存在，失败批次也保留。收集器执行全新完整门禁并核对源码/配置/程序集前后指纹；这会运行整个编译器测试套件。

五种配置为原始 C#、Sharpest dev/release 与 Rust opt-level 0/2。每种配置包括全部单码元值与四个固定值的笛卡尔组合、Unicode 边界、确定性随机与长输入；gzip 中逐条保存两份原始 UTF-16 码元及完整距离，独立 Python 二维矩阵 DP 全量复算。另保留只读/不可访问保护页、同址/重叠输入、非法描述符子进程、实际 .NET 文件调用、实际 DLL 的 IR/汇编与旧字节导出的机器码回归。

此入口测正确性、边界和生成代码，尚未测量运行速度、峰值存活堆、进程内存或构建耗时；不能用它验收性能、内存或 GC 竞争目标。
