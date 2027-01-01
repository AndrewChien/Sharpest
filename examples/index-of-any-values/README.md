# 三值与值集合搜索

`Program.sp` 展示 Span／ReadOnlySpan 的三值 IndexOfAny 和运行时只读候选集合，保留原视图内的首匹配下标，空候选返回 -1。候选集合的顺序不改变输入中的首匹配位置。

```powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/index-of-any-values/Program.sp
```

成功时打印 0，命令退出码为 0。使用 `run examples/index-of-any-values/Program.sp --profile release` 可生成并执行原生程序。

本例使用栈／静态视图，搜索不申请堆存储。接收者在候选求值和搜索期间保持只读借用，实参不能使来源失效。完整契约、支持的标量类型和复杂度边界见 [RFC 0260](../../docs/rfcs/0260-index-of-any-overloads.md)。
