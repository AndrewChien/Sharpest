# 元组数组的名称身份转换

命名、未命名或重命名的元组数组可以共享同一种元素表示。示例用未命名数组初始化命名目标，把 List 内容复制到另一组名称的数组，并通过 ref／in 参数和 Span 操作原缓冲区；最后演示数组移动与临时拥有元素的确定性释放。解释及原生运行的退出码均应为 0。

~~~powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/tuple-array-identity/Program.sp

dotnet run --project src/Sharpest.Cli -c Release -- run examples/tuple-array-identity/Program.sp --profile release -o artifacts/tuple-array-identity.exe
~~~

仅元素名称可以不同，元素数量、位置、底层类型和名义身份须相同；可递归进入嵌套元组、数组和可空元组。本转换保持缓冲区，不逐项重建；普通按值传递转交拥有权，in／ref／out 和内建 CopyTo 沿原位置借用。名称转换不允许绕过只读或活跃借用限制。完整契约见 [RFC 0224](../../docs/rfcs/0224-tuple-array-identity.md)。
