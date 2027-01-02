# List 有效前缀按序遍历

演示 List.ForEach 的有效前缀、Copy 参数、只读泛型包装、静态方法组及无需默认值的委托元素。

在仓库根目录运行：

~~~powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/list-for-each/Program.sp
~~~

成功输出0。遍历共享借用来源，只访问 Count 个元素，不扫描备用容量；正常返回后可清空、复用或移动集合。遍历自身不分配缓冲区，参数和回调成本另计，拥有元素不隐式复制。完整契约见 [RFC 0286](../../docs/rfcs/0286-list-for-each.md)。
