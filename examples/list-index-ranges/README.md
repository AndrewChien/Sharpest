# 按范围查找 List 的首个匹配

示例通过 Row 的 IEquatable<Row> 按 Key 相等，使用 IndexOf(item, index) 和 IndexOf(item, index, count) 跳过前缀、限制窗口，并保留完整 Tag。

从仓库根目录执行：

```powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/list-index-ranges/Program.sp
```

成功输出 0。从下标 1 开始搜索 Key=7 返回绝对下标 2；从下标 3 搜索两个元素返回 4。未命中或合法空窗口返回 -1，index=Count 且 count=0 合法。

范围要求 0 <= index <= Count、0 <= count <= Count - index，空 List 也进行校验。查询保持来源只读借用，不修改或复制缓冲区，不新增查询堆分配；用户 Equals 的资源及 panic 效果保留。完整契约见 [RFC 0270](../../docs/rfcs/0270-list-index-ranges.md)。
