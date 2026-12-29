# 集合有序区间删除

`List<T>.RemoveRange(index,count)` 一次删除连续范围，立即按下标递增清理被删拥有元素，重叠安全地搬移后缀并保持容量。示例覆盖乱序具名实参、零长范围、删除全部以及复用原存储。

```powershell
dotnet run --project src/Sharpest.Cli -c Release --no-build -- build examples/list-remove-range/Program.sp --profile release -o artifacts/list-remove-range.exe
artifacts/list-remove-range.exe
```

契约及与 Rust `Vec::drain` 的对照见 [RFC 0101](../../docs/rfcs/0101-list-remove-range.md)。
