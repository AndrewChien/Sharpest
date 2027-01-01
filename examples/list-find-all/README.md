# List 保序独立过滤

示例使用 FindAll(match) 筛选全部偶数，再以 match: 无捕获 lambda 筛选只读记录。unmanaged 泛型方法接收 in List<T>，返回独立拥有的 List<T>；清空原集合后仍可使用结果。解释结果与原生退出码均应为0。

~~~powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/list-find-all/Program.sp

dotnet run --project src/Sharpest.Cli -c Release -- run examples/list-find-all/Program.sp --profile release -o artifacts/list-find-all.exe
~~~

FindAll 按原序为每个有效元素调用一次谓词，保留匹配元素的 Copy 副本；来源不修改或消费，结果与来源互相独立。结果从空容量开始，按命中项增长；空结果不分配缓冲区，密集结果可能沿现有 List 策略重分配。

当前支持 Copy 元素及可证明 Copy 的泛型；没有合法默认值的非空委托元素也可筛选。拥有元素不隐式复制，回调沿用无捕获限制；参数求值和扫描期间来源受共享借用保护。完整语义、清理与成本契约见 [RFC 0220](../../docs/rfcs/0220-list-find-all.md)。
