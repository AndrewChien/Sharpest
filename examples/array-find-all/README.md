# 数组保序独立筛选

演示Array.FindAll的完整扫描、稳定顺序、结果独立性、Copy记录、只读泛型包装，以及无需默认值的非空委托元素。

在仓库根目录运行：

~~~powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/array-find-all/Program.sp
~~~

成功输出0。筛选共享借用来源，每项谓词恰调用一次；结果按命中数增长并在完成后收缩为精确长度的独立数组。空／无匹配不分配结果缓冲区，增长及最终收缩可能发生重分配。元素须为非借用Copy，不要求默认值。完整契约见[RFC 0284](../../docs/rfcs/0284-array-find-all.md)。
