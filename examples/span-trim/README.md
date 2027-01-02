# Span 首尾裁剪

演示Trim／TrimStart／TrimEnd的单元素、元素集合和char空白形式。Program.sp将UTF-8字节视图去除明确列出的边缘字节，裁剪UTF-16空白，并通过可写结果修改原存储。

在仓库根目录运行：

~~~powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/span-trim/Program.sp
~~~

成功输出0。结果借用原来源，不分配集合或文本副本；原拥有者保持有效，结果活跃时须遵守借用规则。char空集合的专用／泛型重载行为不同，参数名、稳定来源要求和完整契约见 [RFC 0295](../../docs/rfcs/0295-span-trim.md)。
