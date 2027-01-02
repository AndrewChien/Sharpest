# Span 前后缀判断

演示StartsWith／EndsWith对UTF-8字节和显式UTF-16码元视图的判断，以及value:和重叠只读切片。

在仓库根目录运行：

~~~powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/span-affixes/Program.sp
~~~

成功输出0。查询本身不分配中间集合；空value总是匹配，过长value返回false。元素相等沿SequenceEqual规则，包括浮点NaN／正负零及Copy结构体的IEquatable<T>实现。完整契约见 [RFC 0292](../../docs/rfcs/0292-span-affixes.md)。
