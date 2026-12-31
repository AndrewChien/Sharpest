# 条件表达式的公共类型与转换

示例展示自然公共类型优先于外层目标转换、null 位于左分支、元组名称合并，以及开放泛型中所选转换的保持。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/conditional-conversions/Program.sp --profile release -o artifacts/conditional-conversions.exe
```

成功退出码为 0。small 与 other 的自然公共类型为 int，随后调用 int 到 Count 的转换，结果为 7。元组两个首项名称不同，因此合并后使用 Item1；共同的 common 名称保留。

Read 的开放泛型体选择 T 到 int；Number 额外提供反向 int 到 Number 转换时，具体化仍使用原选择。直接在没有目标的普通表达式中选择这两个双向可转换类型，仍须消歧。

逐分支目标转换、惰性执行、拥有移动与借用来源见 [RFC 0185](../../docs/rfcs/0185-conditional-conversions.md)。多个重载目标的转换判断与剩余上下文边界见 [RFC 0186](../../docs/rfcs/0186-conditional-overloads.md)及[条件重载示例](../conditional-overloads/README.md)。
