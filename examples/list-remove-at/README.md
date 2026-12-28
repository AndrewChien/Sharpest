# 原位有序删除

`List<T>.RemoveAt(index)` 立即清理被移除的拥有元素，将后缀按顺序向前搬移，并保留原容量。随后 Add 复用备用位置。

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- build examples/list-remove-at/Program.sp --profile release -o artifacts/list-remove-at.exe
& ./artifacts/list-remove-at.exe
```

成功退出码为0。下标须在 Count 有效范围内；活动元素引用／视图阻止删除。语义见 [RFC 0095](../../docs/rfcs/0095-list-remove-at.md)。
