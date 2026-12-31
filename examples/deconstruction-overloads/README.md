# 隐式 Deconstruct 重载

Parts 按二项／三项输出数量选择实例重载，覆盖声明、赋值、foreach 和接口约束中的具名位置模式。Box<T> 使用泛型扩展重载，并与 Parts 实例解构嵌套组合。接口与实现的声明顺序、输出参数名分别不同。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/deconstruction-overloads/Program.sp --profile release
```

成功退出码为 0。显式输出目标和子模式不参与反向推断或消歧；不同输出类型的同数量候选可能仍有歧义。选择及剩余边界见 [RFC 0162](../../docs/rfcs/0162-deconstruct-overloads.md)，接收者快照和拥有转交见 [RFC 0128](../../docs/rfcs/0128-deconstruct-patterns.md)。
