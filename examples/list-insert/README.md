# 集合有序插入

`List<T>.Insert(index,item)` 在合法下标处移动后缀、放入新值，保持原元素次序；末尾下标可以等于 Count。示例覆盖乱序具名实参、精确满容量后增长、前／中／后插入及插入后的区间删除。拥有元素被移动，最终各清理一次。

```powershell
dotnet run --project src/Sharpest.Cli -c Release --no-build -- build examples/list-insert/Program.sp --profile release -o artifacts/list-insert.exe
artifacts/list-insert.exe
```

契约见 [RFC 0102](../../docs/rfcs/0102-list-insert.md)，Rust 主对照见[完整任务探针](../../benchmarks/list-insert/README.md)。
