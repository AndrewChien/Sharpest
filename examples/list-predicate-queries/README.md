# 只读 List 谓词查询

示例使用 Predicate<int> 和无捕获 lambda 执行 Exists、TrueForAll 及 FindIndex 的三个重载，并以 unmanaged 泛型查询只读记录集合。乱序具名参数记录源码执行顺序；共享别名、空集合及范围搜索同时检查既有借用与结果契约。解释结果和原生退出码均应为0。

~~~powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/list-predicate-queries/Program.sp

dotnet run --project src/Sharpest.Cli -c Release -- run examples/list-predicate-queries/Program.sp --profile release -o artifacts/list-predicate-queries.exe
~~~

FindIndex 返回原集合的绝对下标，无匹配为 -1；startIndex 指定后缀起点，count 限定搜索数量。Exists 在首个 true 处短路，TrueForAll 在首个 false 处短路；空集合分别返回 false 和 true。范围在所有参数求值完成后验证。

查询支持 Copy 元素与 in／ref readonly 来源，不消费或修改集合。算法自身无额外堆分配；回调按自身函数体承担成本。活跃独占元素引用或可写视图阻止从原 List 查询，按值回调不隐式复制拥有元素。完整契约见 [RFC 0218](../../docs/rfcs/0218-list-predicate-queries.md)。
