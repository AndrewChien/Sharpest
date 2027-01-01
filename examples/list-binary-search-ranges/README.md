# 查询有序 List 窗口

示例只要求指定窗口有序，使用 List.BinarySearch(index, count, item, comparer) 返回集合绝对下标，并以 ~result 恢复未命中时的绝对插入点。

从仓库根目录执行：

```powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/list-binary-search-ranges/Program.sp
```

成功输出 0。升序窗口中的 3 返回下标 2，缺失的 5 返回 ~3；显式 Descending 结构体提供降序查询，查找 8 返回 ~2。窗口外的 99 和 -99 不参与比较。

null／无类型 default 选择默认顺序，具体结构体比较器通过 IComparer<T> 静态分派。范围要求 0 <= index <= Count、0 <= count <= Count-index；合法空窗口返回 ~index，空集合同样校验范围。

查询保持来源只读借用，不复制或排序元素，不新增查询堆分配。完整契约见 [RFC 0271](../../docs/rfcs/0271-list-binary-search-ranges.md)。
