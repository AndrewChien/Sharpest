# 使用同一个结构体比较器排序与查询

示例使用带 Descending 字段的 `IComparer<Row>` 结构体，对 Span 和 List 排序后，复用同一比较器进行二分查询。Copy 元素按值比较，Key 与 Tag 的对应关系在排序后保留。

从仓库根目录执行：

```powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/comparer-sort/Program.sp
```

成功输出0。排序返回 void，覆盖当前视图或 List 的 Count 前缀，不改变容量。比较器按值保留独立状态，排序本身不新增堆分配；比较器自己的分配与 panic 效果仍执行。

`comparer:` 选择结构体接口契约，原有 `comparison:` 和 lambda／方法组路径继续使用 Comparison 委托。元素与比较器均须为非借用 Copy 值，完整契约见 [RFC 0265](../../docs/rfcs/0265-comparer-sort.md)。
