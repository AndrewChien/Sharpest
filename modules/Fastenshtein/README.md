# Fastenshtein 静态模块迁移

此目录提供 `Fastenshtein.Levenshtein.Distance` 的 Sharpest 源码迁移，按 UTF-16 **码元**计算编辑距离。

上游仓库为 [DanHarltey/Fastenshtein](https://github.com/DanHarltey/Fastenshtein)，固定提交为 `4083e7423c058e28ab1a517729524761807e1e44`。原始 [StaticLevenshtein.cs](../../third_party/fastenshtein/StaticLevenshtein.cs)、[许可证](../../third_party/fastenshtein/LICENSE)与[逐文件 SHA-256](../../third_party/fastenshtein/upstream.json)保留在 third_party；MIT 版权归属见原许可证。

迁移文件为 [StaticLevenshtein.sp](StaticLevenshtein.sp)，改动仅为：

1. 源文件后缀改为 `.sp`。
2. 增加 `using System;`。
3. `public partial class` 改为 `public static class`，明确仅提供静态模块。
4. 两个 `string` 参数改为 `ReadOnlySpan<char>`。

算法体、循环、分配与求值次序保持原样。输入视图不复制、不归模块释放；非空第二输入仍为每次调用分配一个与其等长的 int[] 工作缓冲区。距离按码元计量，不按 Unicode 标量、字形簇或规范化文本计量。未配对代理项与 NUL 作为普通码元参与比较。

从仓库根目录构建：

```powershell
dotnet run --project src/Sharpest.Cli -c Release --no-build -- build examples/fastenshtein/Program.sp modules/Fastenshtein/StaticLevenshtein.sp --profile release -o artifacts/fastenshtein.exe
dotnet run --project src/Sharpest.Cli -c Release --no-build -- build-library modules/Fastenshtein/StaticLevenshtein.sp --export distance=Fastenshtein.Levenshtein.Distance --profile release -o artifacts/fastenshtein.dll
```

C ABI 与 .NET 文件宿主见 [示例](../../examples/fastenshtein/README.md)，码元/借用/对齐规则见 [RFC 0043](../../docs/rfcs/0043-char-utf16-exports.md)。

当前只迁移上游的静态 Distance 方法。原始实例式 `Levenshtein`、复用工作缓冲区 API、整个 NuGet 包及其完整测试工程尚未迁移。原始 string 的 null 输入行为也不在视图接口中保留；外部 `(null,0)` 描述符按显式 ABI 规则代表空视图。
