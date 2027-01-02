# 数组重叠安全复制

演示 Array.Copy 的完整前缀、指定窗口、同数组重叠、元组名称身份，以及只读泛型来源。

在仓库根目录运行：

~~~powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/array-static-copy/Program.sp
~~~

成功输出0。只复制同类型 Copy 元素，全部实参先按源码顺序执行，再检查范围，最后写入已有目标窗口。复制自身不分配缓冲区，双方保留所有权；同一稳定数组路径支持重叠搬移。完整范围与借用契约见 [RFC 0287](../../docs/rfcs/0287-array-copy.md)。
