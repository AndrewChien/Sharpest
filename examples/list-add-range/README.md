# 连续批次追加与存储复用

`List<T>.AddRange(collection)` 将同类型 Copy 元素从数组、List、Span 或 ReadOnlySpan 追加到有效前缀后。示例先预留容量，再追加只读批次和自身前缀；最后 Clear 并复用原缓冲区。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/list-add-range/Program.sp --profile release
```

成功退出码为 0。容量足够时不分配；需要增长时按完整批次预留，再做连续复制，不逐项调用 Add。支持 `collection:` 和目标类型集合表达式参数。拥有元素不隐式克隆，活跃目标视图或元素引用会阻止追加；直接同变量或相同字段路径的自身追加单独处理。

完整求值、借用和增长契约见 [RFC 0138](../../docs/rfcs/0138-list-add-range.md)，实际 Rust 生成代码对照见[批量追加对照](../../benchmarks/list-add-range/README.md)。
