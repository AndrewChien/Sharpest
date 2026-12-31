# switch 借用结果

示例用 switch 返回 ReadOnlySpan，并用元组分支选择可写 Span。选择不会复制缓冲区；借用结果存活时保护全部候选来源，最后使用后恢复来源访问权限。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/switch-views/Program.sp --profile release
```

成功退出码为 0。同元素类型的 Span／ReadOnlySpan 混合选择推断为只读；返回视图须来自借用输入或静态数据。不能返回本函数的数组／栈缓冲区，也不能借用已在分支结束时释放的守卫局部或拥有负载。

当前同样支持已有标量、字符串、可空、Option／Result 及 readonly ref struct 结果；既有模式捕获限制保持。完整规则见 [RFC 0148](../../docs/rfcs/0148-switch-borrowed-results.md)，生成代码见 [Rust 对照](../../benchmarks/switch-views/README.md)。
