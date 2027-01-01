# 原地排序 List 窗口

示例先按默认顺序排序下标 1 起的三个元素，再用 Descending 结构体改为降序；窗口两端的 99 和 -99 保持原位。两种顺序都可复用相同范围的 BinarySearch 查询。

从仓库根目录执行：

```powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/list-sort-ranges/Program.sp
```

成功输出 0。接口为 List.Sort(index, count, comparer)，null／无类型 default 选择默认顺序，具体结构体比较器名义实现 IComparer<T>。范围要求 0 <= index <= Count、0 <= count <= Count-index，允许末端空窗口，空 List 同样校验。

排序只写指定窗口，保持 Count、Capacity 和完整元素；不创建结果集合或新增算法堆分配。参数求值期间允许短暂共享读取来源，排序时要求独占访问。完整契约见 [RFC 0272](../../docs/rfcs/0272-list-sort-ranges.md)。
