# List 取值与反向查找

示例用 Find 取得首个偶数，用 FindLast 取得末个偶数，并以 FindLastIndex 的三个重载查询原集合下标。只读记录通过 unmanaged 泛型进行末项查询；未命中时得到默认记录。解释结果与原生退出码均应为0。

~~~powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/list-find/Program.sp

dotnet run --project src/Sharpest.Cli -c Release -- run examples/list-find/Program.sp --profile release -o artifacts/list-find.exe
~~~

反向起点包含在搜索范围内。例如 startIndex:4、count:3 搜索下标4、3、2，结果仍为原集合的绝对下标。空集合允许起点-1、数量0；非空集合的起点必须位于有效元素内，即使数量为0也如此。

Find／FindLast 返回 Copy 元素副本，未命中返回 default(T)，不执行显式无参构造。元素还须有合法默认值，非空委托及含必需委托字段的结构体不能使用这两个取值方法，但仍可用 FindLastIndex 查下标。查询共享借用来源，支持 in／ref readonly，不修改或消费集合；算法自身不新增堆分配。完整契约见 [RFC 0219](../../docs/rfcs/0219-list-find-and-reverse-queries.md)。
