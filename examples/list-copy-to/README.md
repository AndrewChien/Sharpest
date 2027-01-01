# List 复制到已有数组

示例先把集合有效前缀复制到带哨兵的已有数组，再用具名重排复制指定来源区间；清空来源后，目标仍保留独立副本。泛型方法通过 in List<T> 与 ref T[] 处理 Copy 记录，不创建传输数组；空集合及两侧末尾零长范围同样可用。解释结果与原生退出码均应为0。

~~~powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/list-copy-to/Program.sp

dotnet run --project src/Sharpest.Cli -c Release -- run examples/list-copy-to/Program.sp --profile release -o artifacts/list-copy-to.exe
~~~

支持 CopyTo(array)、CopyTo(array,arrayIndex)、CopyTo(index,array,arrayIndex,count) 及对应具名参数。接收者和每个实参按源码顺序各求值一次，全部实参完成后检查来源 Count 范围、目标起点及剩余容量；只写所选区间，不消费两侧、不新增分配或重分配。需要新建拥有数组时使用 ToArray。

输入须为现有 Copy 元素，泛型可使用 unmanaged 约束；目标须为同元素类型的可写数组。来源共享借用与目标两阶段独占借用保护参数及复制，活跃目标引用／视图仍阻止调用。拥有元素不隐式克隆，容量不足或越界沿现有致命 panic 终止。完整语义和实现成本见 [RFC 0223](../../docs/rfcs/0223-list-copy-to.md)。
