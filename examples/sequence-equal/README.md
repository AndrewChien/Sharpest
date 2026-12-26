# 标量视图内容相等

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/sequence-equal/Program.sp --profile release
```

成功退出码为0。示例比较 UTF-16 子区间，保留 NUL 和未配对代理码元，检查长度不同和空视图，并在最后一次比较后恢复拥有者修改权限。

当前 `SequenceEqual` 接受 int/byte/char/bool 的 Span 或 ReadOnlySpan 接收者，以及同元素只读视图或可转换的数组／可写视图参数；支持 `other:`。同一个可写视图可以自比较，共享只读视图可重叠。`array.AsSpan().SequenceEqual(array)` 仍可能与临时可写借用冲突，应通过同一具名视图或事先取得的只读视图表达。

自定义比较器、用户相等接口、结构体／可空元素、静态 MemoryExtensions 调用与显式泛型实参仍待实现。契约见 [RFC 0067](../../docs/rfcs/0067-scalar-sequence-equal.md)。
