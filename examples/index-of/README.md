# 单值视图搜索

`Program.sp` 沿用 C# 的 `IndexOf(value)` 语法，在 UTF-16 行中定位等号，并搜索栈上的 byte 缓冲区。

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- build examples/index-of/Program.sp --profile release -o artifacts/index-of.exe
./artifacts/index-of.exe
```

支持 `Span<T>`／`ReadOnlySpan<T>` 的 int、byte、char、bool 元素，返回视图内首匹配下标，未匹配或空视图返回 `-1`。搜索只读借用来源且不分配；接收者和搜索值按顺序各求值一次。完整契约见 [RFC 0089](../../docs/rfcs/0089-index-of.md)。
