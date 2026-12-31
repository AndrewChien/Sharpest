# 属性模式

`Program.sp` 演示字段／getter、点分可空路径、位置与属性组合、switch 守卫、Span 长度及 Option 递归负载。成功退出 0。

在仓库根目录构建编译器后运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release --no-build -- check examples/property-patterns/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- interpret examples/property-patterns/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- build examples/property-patterns/Program.sp --profile release -o artifacts/property-patterns.exe
./artifacts/property-patterns.exe
```

is 不消费原拥有来源；字段借用原存储，getter 返回的拥有结果在当前属性路径查询出口清理，捕获仍只允许独立 Copy 值。switch 的拥有选择值仍移入私有快照。点分路径先检查可空中间值，Option／Result 的负载需要在同一子句明确活动状态。

不同属性路径和标签不共享 getter／Deconstruct 调用，未实现完整 C# 决策 DAG。列表模式及新建切片结果的拥有捕获见[示例](../list-patterns/README.md)，原拥有值及借用视图仍不能隐式转交；覆盖无法证明时使用无守卫兜底。完整契约见 [RFC 0133](../../docs/rfcs/0133-property-patterns.md)。
