# 使用结构体 IComparer 查询自定义顺序

示例先以 `Comparison<Row>` 方法组按 Key 降序排序，再通过实现 `IComparer<Row>` 的 Copy 结构体查询可写／只读切片和 List。排序与查询复用同一比较逻辑，不构造接口对象或装箱。

从仓库根目录执行：

```powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/comparer-binary-search/Program.sp
```

成功输出0。命中返回当前视图的相对下标，未命中返回插入点的按位取反；List 仅查询 Count 前缀。Span 双参数名为 `value`／`comparer`，List 为 `item`／`comparer`，具名参数按源码顺序求值。

元素与比较器均须为非借用 Copy 值。比较器按值保留独立状态，查询本身不新增堆分配，比较器自己的分配与 panic 效果仍执行。当前范围及限制见 [RFC 0264](../../docs/rfcs/0264-comparer-binary-search.md)。
