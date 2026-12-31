# 可空 switch 模式

`Program.sp` 演示可空标量的关系模式、null 覆盖、and 右侧 var 收窄、when 守卫和 bool? 的全部状态，并将可空拥有对象通过只读守卫转交给结果。成功退出 0。

在仓库根目录构建编译器后运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release --no-build -- check examples/nullable-switch-patterns/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- interpret examples/nullable-switch-patterns/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- run examples/nullable-switch-patterns/Program.sp --profile release
```

匹配保存单次输入快照。表达式须覆盖 null 和完整非空负载域；`>0 and var number` 的 number 是底层 int。拥有输入沿 switch 的既有契约消费，守卫内的捕获只读，守卫接受后才允许转交；失败守卫不会提前移动负载。

详细契约见 [RFC 0115](../../docs/rfcs/0115-nullable-switch-patterns.md)。这不表示可空 switch 语句、字符串内容模式或完整递归模式已经开放。
