# switch 位置分支

`Program.sp` 演示嵌套记录／元组分支、when、bool 元组穷尽证明、可空位置标签与 goto case null，以及拥有 Deconstruct 输出的清理。成功退出 0。

在仓库根目录构建编译器后运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release --no-build -- check examples/positional-switches/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- interpret examples/positional-switches/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- build examples/positional-switches/Program.sp --profile release -o artifacts/positional-switches.exe
./artifacts/positional-switches.exe
```

选择表达式只求值一次，模式成功后才初始化 Copy 捕获，再运行守卫。表达式须证明穷尽，语句允许无匹配继续；default 在全部普通标签失败后执行。元组覆盖保留位置相关性，无法证明时可补无守卫兜底。

拥有输入会移入 switch 私有快照，拥有方法输出在每次查询出口清理，位置捕获仍只允许独立 Copy 值。要保留原拥有来源，请使用[非消费 is 查询](../positional-patterns/README.md)。普通可写 Copy struct 局部仍保留直接实例接收者；不同标签不共享 Deconstruct 调用。

属性模式见[示例](../property-patterns/README.md)；列表模式及新建切片结果的拥有捕获见[示例](../list-patterns/README.md)，原拥有值及借用视图仍不能隐式转交。语义、覆盖证明预算与资源契约见 [RFC 0132](../../docs/rfcs/0132-positional-switches.md)。
