# 按元素 IEquatable 搜索、比较与删除

Row 同时实现 `IComparable<Row>` 和 `IEquatable<Row>`，都只比较 Key。示例先按默认顺序排序，再执行单值／候选集合搜索、二分查询、序列相等，以及 List.Contains／Remove；Tag 完整保留，不参与相等。

从仓库根目录执行：

```powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/equatable-sequences/Program.sp
```

成功输出0。IndexOf 返回首匹配下标，Remove 仅删除首项且保持后缀顺序和容量。SequenceEqual 通过具体 Equals 逐项比较，Tag 不同的相同 Key 序列仍然相等。

元素须为非借用 Copy 结构体，比较采用静态调用，不需要接口对象、装箱或外置比较器。可变 Equals 使用每次比较的新快照，不回写来源或调用者针值；建议使用只读且一致的相等实现。完整契约见 [RFC 0267](../../docs/rfcs/0267-equatable-sequences.md)。
