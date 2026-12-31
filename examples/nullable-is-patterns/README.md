# 可空 is 模式

`Program.sp` 演示可空标量的 null／常量／关系／逻辑模式、Copy 负载与整个可空值捕获、只读记录负载，以及拥有临时值的状态查询。成功退出 0。

在仓库根目录构建编译器后运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release --no-build -- check examples/nullable-is-patterns/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- interpret examples/nullable-is-patterns/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- run examples/nullable-is-patterns/Program.sp --profile release
```

`int? value is int number` 只在非空时初始化 number；单独的 `var whole` 保留整个可空值。`and` 右侧会使用左侧的静态收窄类型，例如 `value is >0 and var number` 的 number 是 int。查询只求值一次，空状态不读取负载；命名拥有捕获仍拒绝，拥有类型可继续做无捕获状态查询。

详细契约见 [RFC 0114](../../docs/rfcs/0114-nullable-is-patterns.md)。这不表示完整的可空运算、递归模式或 C#／BCL 兼容。
