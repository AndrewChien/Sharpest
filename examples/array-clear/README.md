# 数组默认值清空

演示 Array.Clear 的完整与 index／length 范围入口、窗口外内容保留、末端零窗口、泛型及记录／可空委托默认值。

在仓库根目录运行：

~~~powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/array-clear/Program.sp
~~~

成功输出0。清空临时可写借用来源，不新增清空堆分配，也不调用元素构造；元素须为非借用 Copy 且有合法默认值。非空委托及必需委托字段不能清空，可空委托可以写入null，bool?等按实际默认表示写入。调用从数组推断元素类型，不使用显式`Clear<T>`。完整契约见 [RFC 0281](../../docs/rfcs/0281-array-clear.md)。
