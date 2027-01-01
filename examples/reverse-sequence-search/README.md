# Contains 与反向序列搜索

示例通过 Row 的 IEquatable<Row> 契约按 Key 比较，保留完整 Tag。Span.LastIndexOf 返回当前视图内最后一个匹配下标；List.LastIndexOf 的范围重载返回集合绝对下标，index 是包含在范围内的末端，count 是向前搜索的元素数。

从仓库根目录执行：

```powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/reverse-sequence-search/Program.sp
```

成功输出 0。示例中切片内最后一个 Key=7 的下标为 1，完整 Span 和 List 中为 2；查询不修改元素、List 的 Count 或容量，也不复制或反转来源。

Contains／LastIndexOf 同时支持现有标量和非借用 Copy 的 IEquatable 元素。List 还支持 LastIndexOf(item)、LastIndexOf(item, index)、LastIndexOf(item, index, count)；完整范围规则、空集合特殊行为、求值顺序及借用边界见 [RFC 0268](../../docs/rfcs/0268-reverse-sequence-search.md)。
