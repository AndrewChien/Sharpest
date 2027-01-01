# List 原位反转

示例先反转完整的拥有对象集合，再通过无约束泛型方法反转指定子区间；随后追加元素，检查有效顺序及原容量保持。含拥有字段的 Entry 作为完整值交换，字段与负载不会错配。空集合支持无参数调用和合法零长范围。解释结果和原生退出码均应为0。

~~~powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/list-reverse/Program.sp

dotnet run --project src/Sharpest.Cli -c Release -- run examples/list-reverse/Program.sp --profile release -o artifacts/list-reverse.exe
~~~

Reverse() 只反转 Count 有效前缀；Reverse(index,count) 要求 0<=index<=Count、0<=count<=Count-index，支持 index:／count: 并按源码顺序求值。反转不分配、重分配、克隆或释放元素，保留 Count、Capacity 和缓冲区；正常退出仍完整释放每个拥有负载。

输入不要求 Copy 或 unmanaged，接收者须可写；参数期间允许临时共享查询，不能使来源失效，活跃元素引用或视图仍阻止反转。非法范围按现有致命 panic 终止，零大小元素同样检查范围。语义、权限和实现成本见 [RFC 0222](../../docs/rfcs/0222-list-reverse.md)。
