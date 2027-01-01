# 数组原地排序

示例使用 System.Array.Sort 的默认顺序、范围重载和 Comparison<T>，并以 IComparable<T> 结构体演示泛型排序。调用临时借用数组，返回后仍可继续读取、修改或移动；排序自身不创建新缓冲区。

从仓库根目录执行：

```powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/array-sort/Program.sp
```

成功输出 0。范围名称为 index／length，允许具名参数重排和末端零长窗口；排序不稳定。元素当前需要 Copy，默认用户结构体需要 IComparable<T>，否则可显式提供 Comparison<T>。可变 CompareTo 操作元素快照，不回写接收者状态；建议使用只读、顺序一致的实现。

当前不支持 Array.Sort 方法组转换、IComparer 参数或键值双数组排序，详细契约见 [RFC 0275](../../docs/rfcs/0275-array-sort.md)。
