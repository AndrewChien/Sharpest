# 从尾部查找任一候选值

示例使用 LastIndexOfAny 查找最后一个分隔码元，包含双值、三值和候选只读视图形式，并展示 IEquatable<Row> 用户结构体按 Key 匹配而保留 Tag。

从仓库根目录执行：

```powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/last-index-of-any/Program.sp
```

成功输出 0。完整文本的最后一个分隔符下标为 5；text[1..5] 的返回值相对于切片，为 2。候选的排列不改变默认相等下的最后匹配下标；空输入或空候选返回 -1。

搜索保持两侧只读借用，不复制或反转输入、不新增候选缓冲区分配。用户 Equals 使用逐次完整快照并保留其资源和 panic 效果，完整契约见 [RFC 0269](../../docs/rfcs/0269-last-index-of-any.md)。
