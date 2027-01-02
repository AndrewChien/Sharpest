# Span 连续子序列搜索

演示IndexOf／LastIndexOf在UTF-8字节视图中查找路径和行分隔符，以及UTF-16码元视图中的重叠匹配。

在仓库根目录运行：

~~~powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/span-sequence-search/Program.sp
~~~

成功输出0。结果为当前视图内完整匹配的起点，未命中为-1；空value的首下标为0、末下标为来源Length。查询自身不分配中间集合，使用既有默认值相等及借用规则。算法当前不保证最坏情况线性时间，完整范围见 [RFC 0293](../../docs/rfcs/0293-span-sequence-search.md)。
