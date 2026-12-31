# 可空合并赋值

`Program.sp` 演示 `??=` 的惰性右侧、下标单次求值、拥有结果的只读借用／移动、可写自动属性和来自 ref 输入的只读视图返回。成功退出 0。

在仓库根目录构建编译器后运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release --no-build -- check examples/coalesce-assignment/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- interpret examples/coalesce-assignment/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- run examples/coalesce-assignment/Program.sp --profile release
```

独立语句保留拥有目标，按值接走拥有结果会移动目标，之后不能继续读取原位置。省略 in 的只读调用保留来源，并在借用期间禁止替换或移动；自动属性和拥有集合元素仍不能按值移出。目标已非空时不执行右侧，也不会为右侧分配资源。

结果类型、初始化与当前只读负载投影边界见 [RFC 0120](../../docs/rfcs/0120-null-coalescing-assignment.md)。
