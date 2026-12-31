# 集合表达式

`Program.sp` 演示 `[first, ..source, last]` 构造数组、List 和栈视图，以及构造完成后的列表模式查询。成功退出 0。

在仓库根目录构建编译器后运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release --no-build -- check examples/collection-expressions/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- interpret examples/collection-expressions/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- build examples/collection-expressions/Program.sp --profile release -o artifacts/collection-expressions.exe
./artifacts/collection-expressions.exe
```

目标类型必须明确，`var value = [1, 2]` 仍拒绝。展开支持数组／List／Span 的 Copy 元素，借用原来源并复制出独立内容；后续表达式不能修改尚未复制的来源。普通非展开的拥有元素按原规则移动。

数组与 List 按完整长度创建目标缓冲区，List 容量等于 Count，不通过临时集合增长。同类型 Copy 展开使用批量复制，含展开的 List 直接初始化最终缓冲区，详见 [RFC 0137](../../docs/rfcs/0137-collection-bulk-copy.md)；Span 及动态 ReadOnlySpan 使用新的 unmanaged 栈缓冲区；无展开的纯常量 ReadOnlySpan 可使用静态只读区并返回，见 [RFC 0136](../../docs/rfcs/0136-static-readonly-span-data.md)。这些视图不新增目标堆分配，非空栈结果不能返回，也没有自动堆回退；需要返回拥有内容时使用数组或 List。

`new List<int>() { 1, 2, 3 }` 继续使用既有 Add 增长规则，与集合表达式的容量约定不同。详细顺序、长度上限、字符串编码边界与所有权规则见 [RFC 0135](../../docs/rfcs/0135-collection-expressions.md)。
