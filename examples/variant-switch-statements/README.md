# Option／Result switch 语句

`Program.sp` 演示内建状态／负载属性模式、错误分支的关系与捕获、只读守卫拒绝后重试、Option<bool> 全部状态及拥有捕获经 goto default 清理。成功退出 0。

在仓库根目录构建编译器后运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release --no-build -- check examples/variant-switch-statements/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- interpret examples/variant-switch-statements/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- run examples/variant-switch-statements/Program.sp --profile release
```

选择值只求一次。拥有输入在进入 switch 时消费，守卫捕获只读，接受后才接管负载；没有捕获或匹配的负载在退出时清理。语句允许不穷尽，能够证明完整覆盖时不会添加无匹配路径。goto default 直接进入目标体，不执行目标捕获或守卫。

详细契约见 [RFC 0117](../../docs/rfcs/0117-variant-switch-statements.md)。Option／Result 的 is、更广递归／属性／列表模式仍未开放。
