# 列表模式

`Program.sp` 演示数组／List 的独立拥有切片、Span 的嵌套子视图查询、Count 加索引器的用户形状，以及按长度证明穷尽的 switch。成功退出 0。

在仓库根目录构建编译器后运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release --no-build -- check examples/list-patterns/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- interpret examples/list-patterns/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- build examples/list-patterns/Program.sp --profile release -o artifacts/list-patterns.exe
./artifacts/list-patterns.exe
```

长度读取一次，先判断长度，再从左到右查询元素；后缀索引使用缓存长度。直接丢弃元素不读索引器，裸 `..` 不产生切片结果。

数组／List 的有效切片子模式物化 Copy 元素的独立副本，包括嵌套列表测试；非空时有分配和复制成本。新拥有切片先暂存，整个模式成功后才交给捕获，后项失败则清理。原拥有元素和整个输入仍不能通过查询捕获隐式转交；is 保留原来源，switch 的拥有输入仍移入私有快照。

Span／ReadOnlySpan 的切片子模式只借用来源、不复制内容，当前不能命名捕获视图。用户形状可提供按值 `Slice(int start, int length)`；UTF-8 string 不能直接按 UTF-16 字符列表匹配。完整边界与覆盖规则见 [RFC 0134](../../docs/rfcs/0134-list-patterns.md)。
