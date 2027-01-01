# floating-step

演示 float／double 的相邻可表示值查询：BitIncrement 朝正无穷方向移动一步，BitDecrement 朝负无穷方向移动一步。包含 1 附近的往返、次正规数到符号零、零到 Epsilon、有限极值与无穷，以及方法组和视图初始化。

从仓库根目录运行：

~~~powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/floating-step/Program.sp

dotnet run --project src/Sharpest.Cli -- run examples/floating-step/Program.sp --profile release
~~~

成功时结果为0。Math 的两个方法接收并返回 double；MathF 接收并返回 float，基本类型静态方法保持自身精度。这里的“一步”取决于输入附近的浮点间隔，不能用统一加减 Epsilon 代替。

这些调用不是语言常量，集合初始化沿运行时路径执行。完整接口、NaN 位模式及边界见 [RFC 0253](../../docs/rfcs/0253-floating-step.md)。此示例用于演示功能，未承担 Rust 性能／内存对照。
