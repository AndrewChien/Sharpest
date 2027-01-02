# 数组只读谓词查询

演示 Array.Exists／TrueForAll、Find／FindLast、完整及范围下标查询、Copy 记录默认值、可空默认值、只读泛型借用和空数组反向范围。

在仓库根目录运行：

~~~powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/array-predicate-queries/Program.sp
~~~

成功输出0。查询按指定方向短路扫描，共享借用来源，不消费数组或新增查询堆分配。元素须为非借用 Copy；Find／FindLast 还要求合法默认值，未命中不执行用户构造。反向 startIndex 是包含式起点，空数组只接受 -1 起点及0数量。完整契约见 [RFC 0282](../../docs/rfcs/0282-array-predicate-queries.md)。
