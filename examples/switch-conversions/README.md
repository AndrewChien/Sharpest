# switch 表达式的结果类型与转换

示例展示独立于分支顺序的自然结果类型、自然结果到外层类型的转换、逐分支目标转换、元组名称合并、泛型绑定保持和数组分支的借用。

Number 与 int 分支得到 int 结果。Count 同时提供 byte 和 int 转换，但 switch 的自然类型为 int，所以调用 int 到 Count 的转换，Value 为 7。另一个 switch 的 int 自然结果不能整体隐式转为 byte，而两个常量分支都能转换，因此 small 可以使用逐分支目标转换。

left 和 right 的第一个元素名称不同，结果使用 Item1；共同的 common 名称保留。Read<T> 在开放体中选中 int，BidirectionalNumber 额外提供反向转换时仍保持原选择。Read 的数组实参在选定 ReadOnlySpan 重载后分别建立借用，调用结束后 first 仍可读取。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/switch-conversions/Program.sp
dotnet run --project src/Sharpest.Cli -c Release -- run examples/switch-conversions/Program.sp --profile dev -o artifacts/switch-conversions-dev.exe
dotnet run --project src/Sharpest.Cli -c Release -- run examples/switch-conversions/Program.sp --profile release -o artifacts/switch-conversions.exe
```

解释结果和原生退出码均为 0。结果推断不改变模式穷尽、守卫顺序、分支作用域和资源规则，具体边界见 [RFC 0187](../../docs/rfcs/0187-switch-conversions.md)。多个重载目标的调用见[switch 实参重载选择](../switch-overloads/README.md)。
