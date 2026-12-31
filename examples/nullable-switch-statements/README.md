# 可空 switch 语句

`Program.sp` 演示 T? 的 null／关系／逻辑标签、and 右侧捕获收窄、when 守卫、bool? 全部状态及 goto case null，并通过守卫失败后的整个可空拥有捕获提取 Leaf。成功退出 0。

在仓库根目录构建编译器后运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release --no-build -- check examples/nullable-switch-statements/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- interpret examples/nullable-switch-statements/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- run examples/nullable-switch-statements/Program.sp --profile release
```

选择值只求一次。语句允许不穷尽，无匹配时继续执行后续语句；default 最后尝试。拥有输入在进入时消费，守卫捕获只读，接受后才转交；未转交的负载在退出 switch 时清理。goto case/default 直接进入目标体，不执行目标捕获或守卫。

详细契约见 [RFC 0116](../../docs/rfcs/0116-nullable-switch-statements.md)。字符串内容及更广递归模式、Option／Result 的 switch 语句仍未开放。
