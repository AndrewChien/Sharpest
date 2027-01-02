# 数组原地填充

演示 Array.Fill 的完整与 startIndex／count 范围重载、窗口外内容保留、共享读取、末端零窗口、泛型 Copy 记录和可空值。

在仓库根目录运行：

~~~powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/array-fill/Program.sp
~~~

成功输出0。填充临时可写借用来源，保留数组所有权和长度，不新增填充堆分配；当前元素须为非借用 Copy，拥有资源不能隐式复制。全部参数求值后才检查范围和写入，零窗口也保留值表达式效果。完整契约见 [RFC 0280](../../docs/rfcs/0280-array-fill.md)。
