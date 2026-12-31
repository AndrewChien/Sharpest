# is 位置模式

`Program.sp` 演示嵌套元组／Copy 记录、位置捕获、最外层 not、可空元组、可写 struct 接收者和拥有 out 输出的嵌套查询。成功退出 0。

在仓库根目录构建编译器后运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release --no-build -- check examples/positional-patterns/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- interpret examples/positional-patterns/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- build examples/positional-patterns/Program.sp --profile release -o artifacts/positional-patterns.exe
./artifacts/positional-patterns.exe
```

输入只求值一次，整个正向模式成功后才写入用户捕获；最外层 not 反转条件边，因此提前返回后仍可使用已经匹配的变量。拥有输入保持原所有权，拥有 out 输出在查询出口清理，捕获只复制独立 Copy 值。

可写 Copy struct 的普通局部直接作为实例接收者，因此本例 mutable.X 变为 4。字段／元素／ref 位置等 Copy 表达式先取值，只读 Copy 来源也允许防御性复制；拥有 struct 需要只读 Deconstruct 才能非消费查询。该规则与[声明解构](../deconstruction/README.md)不同。

switch 位置分支见[示例](../positional-switches/README.md)；属性模式见[示例](../property-patterns/README.md)；列表模式及新建切片结果的拥有捕获见[示例](../list-patterns/README.md)，原拥有值及借用视图仍不能隐式转交。完整范围与求值、资源规则见 [RFC 0131](../../docs/rfcs/0131-positional-is-patterns.md)。
