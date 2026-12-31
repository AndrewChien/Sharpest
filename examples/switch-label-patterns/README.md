# switch 模式标签与守卫

`Program.sp` 演示标量类型捕获、关系模式、when 内的拥有 out 声明，以及字符串逻辑模式与守卫。成功退出 0；fallback 对象在对应分支退出时沿既有所有权规则释放。

在仓库根目录构建编译器后运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release --no-build -- check examples/switch-label-patterns/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- interpret examples/switch-label-patterns/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- run examples/switch-label-patterns/Program.sp --profile release
```

选择表达式只求值一次，模式成功后才执行守卫，失败继续尝试下一标签。捕获与命名 out 输出限于所在分支；合并标签的共同分支体不能读取只由其他标签赋值的变量。字符串仍只读匹配初始内容，不隐式消费或复制输入。

字符串捕获、Option／Result 语句匹配、跨分支共享裸声明和一般 goto 仍未开放。分支体的局部声明需要显式大括号。详细契约见 [RFC 0112](../../docs/rfcs/0112-switch-label-patterns.md)。
