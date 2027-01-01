# 按元素 IComparable 默认顺序排序与查询

示例让 Row 名义实现 `System.IComparable<Row>`，直接对 Span／List 使用 `Sort()`，再通过 Span／ReadOnlySpan／List 的单参数 `BinarySearch` 查询。排序搬移完整 Key／Tag 字段，不需要额外比较器。

从仓库根目录执行：

```powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/comparable-sequences/Program.sp
```

成功输出0。排序覆盖当前视图或 List 的 Count 前缀，容量不变；查询命中返回相对下标，未命中返回插入点的按位取反。Span 单参数名为 comparable，List 为 item。

元素须为非借用 Copy 结构体，支持记录、泛型和含可空字段的值。CompareTo 静态调用，无接口对象或装箱，排序和查询自身不新增堆分配；用户比较自己的资源和 panic 效果仍执行。

建议使用只读且顺序一致的 CompareTo。可变接收者使用 Sharpest 快照语义，不回写容器或调用者针值；与 .NET 默认排序的可变结构体行为存在差异。完整契约与当前边界见 [RFC 0266](../../docs/rfcs/0266-comparable-sequences.md)。
