# 集合元素的引用返回

Buffer<T> 的 ref 索引器直接返回数组元素位置；At／Peek 分别从 Span／ReadOnlySpan 返回可写／只读元素引用。Main 使用泛型索引器原位更新数组，并通过借用函数修改调用者的 stackalloc 缓冲区。Peek(scratch, 1) 从 Span<int> 到 ReadOnlySpan<T> 推断 T，无需显式类型实参；推断和重载边界见 [RFC 0168](../../docs/rfcs/0168-span-call-inference.md)。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/element-references/Program.sp --profile release
```

成功退出码为 0。返回引用存续期间，编译器保守保护整个来源集合；不能通过其他别名写入、移动或替换来源。拥有元素须完整覆盖或通过会恢复输入的 ref 函数替换。参见 [RFC 0167](../../docs/rfcs/0167-element-reference-returns.md)及[引用 getter 契约](../../docs/rfcs/0166-reference-getters-indexers.md)。
