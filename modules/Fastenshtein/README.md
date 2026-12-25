# Fastenshtein 模块迁移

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

实例式的可复用算法另提供 [ReusableLevenshtein.sp](ReusableLevenshtein.sp)，来源为同一提交的 [Levenshtein.cs](../../third_party/fastenshtein/Levenshtein.cs)。创建时拥有一份 char[] 输入副本和一个等长 int[] 工作行，连续调用 `DistanceFrom(ReadOnlySpan<char>)` 不重新分配工作行；状态以拥有型 struct 内联存放，唯一拥有两份缓冲区，在作用域结束时确定性释放；没有额外的 class 外壳堆分配。算法按 UTF-16 码元计算，实例不可并发使用。

迁移差异：类型改名为 ReusableLevenshtein，避免依赖未开放的 partial 合并，并由 class 改为拥有型 struct；string 字段改为拥有型 char[]，构造函数改为显式 `Create(ReadOnlySpan<char>)` 工厂并复制输入，StoredLength 属性改为带 `[ReadOnlyReceiver]` 的 `StoredLength()` 方法；readonly 字段修饰符暂未开放，因此私有字段暂不写 readonly。DistanceFrom 使用普通可写实例接收者，其两个原始 var 局部改为 Span<int> / ReadOnlySpan<char> 借用，保留其余算法体。拥有数组字段使该 struct 不可隐式复制；赋值和值传参转移所有权，移动后的来源不能继续使用。不能用 default 或未初始化拥有字段的 new() 构造它；使用 Create 工厂。接收者规则见 [RFC 0044](../../docs/rfcs/0044-instance-receivers.md)。

```csharp
var distance = Fastenshtein.ReusableLevenshtein.Create(stored);
int first = distance.DistanceFrom(query);
int second = distance.DistanceFrom(nextQuery);
int length = distance.StoredLength();
```

可运行示例与构建命令见 [fastenshtein-reusable](../../examples/fastenshtein-reusable/README.md)。Rust 主对照和重放入口见 [可复用模块验证说明](../../benchmarks/fastenshtein/reusable/README.md)。整个 NuGet 包、原始构造函数/属性 API 及其完整测试工程仍未迁移。原始 string 的 null 输入行为不在视图接口中保留；外部 `(null,0)` 描述符按显式 ABI 规则代表空视图。
