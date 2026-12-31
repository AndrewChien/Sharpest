# Option／Result is 查询

`Program.sp` 演示状态与直接负载查询、最外层 not 捕获、Copy 快照、整个 Copy 值捕获，以及拥有值在查询后的显式消费。成功退出 0。

在仓库根目录构建编译器后运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release --no-build -- check examples/variant-is-patterns/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- interpret examples/variant-is-patterns/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- run examples/variant-is-patterns/Program.sp --profile release
```

`{ IsErr: true, Error: < 0 and var error }` 仅在活动错误负载为负数时复制 error。Value／Error 必须与对应状态写在同一属性模式中；先检查状态再读取负载。查询不消费原值，拥有负载可以做精确类型检查或显式丢弃；命名捕获只允许 Copy 类型。

详细契约见 [RFC 0118](../../docs/rfcs/0118-variant-is-patterns.md)。这不表示已经支持嵌套属性、借用负载捕获或完整 C#／BCL。
