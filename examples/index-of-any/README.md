# 双值视图搜索

`Span<T>`／`ReadOnlySpan<T>.IndexOfAny(value0,value1)` 查找任一值最早出现的位置；空视图和未匹配返回 `-1`。当前元素支持已有整数、char、bool 和 float／double；三值及值集合形式见[新示例](../index-of-any-values/README.md)。

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- build examples/index-of-any/Program.sp --profile release -o artifacts/index-of-any.exe
& ./artifacts/index-of-any.exe
```

搜索借用现有存储，不分配或保存来源。完整 UTF-16 码元参与比较；返回的下标相对于接收视图。详细边界见 [RFC 0077](../../docs/rfcs/0077-index-of-any.md)。
