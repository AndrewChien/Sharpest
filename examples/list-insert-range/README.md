# 连续批次有序插入

`List<T>.InsertRange(index, collection)` 将同类型 Copy 元素从数组、List、Span 或 ReadOnlySpan 插入到指定位置，原后缀保持顺序。示例先在中间插入只读批次，再在容量足够时将自身完整前缀插入中间，并检查全部结果。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/list-insert-range/Program.sp --profile release
```

成功退出码为 0。支持 `index:`、`collection:`，全部具名时可以换序；接收者先求值，实参按源码顺序求值。允许 `index == Count`；空来源仍检查下标。容量不足时整批预留，后缀只搬移一次，自身插入不创建临时元素缓冲区。

来源须为同类型 Copy 元素；活跃目标借用、拥有元素隐式克隆及通用枚举器来源拒绝。完整契约见 [RFC 0139](../../docs/rfcs/0139-list-insert-range.md)，生成代码见 [Rust 对照](../../benchmarks/list-insert-range/README.md)。
