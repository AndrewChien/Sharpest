# Predicate 与 List 批量删除

示例将 Predicate<int> 传入 unmanaged 泛型方法，删除偶数；随后用无捕获 lambda 从只读记录集合中删除标记项。两组都检查保留顺序、删除数量、Count 和容量。解释结果与原生退出码均应为0。

~~~powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/list-remove-all/Program.sp

dotnet run --project src/Sharpest.Cli -c Release -- run examples/list-remove-all/Program.sp --profile release -o artifacts/list-remove-all.exe
~~~

RemoveAll(match)／match: 接受 Predicate<T>，true 删除、false 保留，返回删除数量。当前支持 Copy 元素；拥有元素不会被隐式复制给按值谓词。算法使用一次原位稳定压缩，保留缓冲区和容量，不新增中间集合或分配；回调函数体仍可按自身规则显式分配。

Predicate<T> 是非空 Copy 函数指针，与 Func<T,bool> 保持不同的名义身份。回调沿用现有无捕获限制；来源需要独占权限，活跃元素借用或视图阻止批量删除。完整语义、失败及实现契约见 [RFC 0217](../../docs/rfcs/0217-list-remove-all.md)。
