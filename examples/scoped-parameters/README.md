# scoped 参数

`Program.sp` 展示按值视图、in／ref 输入、委托及自然 lambda 的 scoped 参数。Window 可以使用临时 scratch，同时只从未限定的 values 保留借用；Select 返回 values，调用结束后 scratch 可以继续修改。

```powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/scoped-parameters/Program.sp
```

成功时打印 0，命令退出码为 0。使用 `run examples/scoped-parameters/Program.sp --profile release` 可生成并执行原生程序。

scoped 不改变现有参数表示或增加运行时分配。它限制借用逃逸，不能从 scoped 输入返回引用／视图或初始化返回聚合的借用字段；返回 Copy 值仍合法。普通值类型或拥有数组的按值参数不能直接写 scoped，需要按已有规则选择引用或视图。局部 scoped 另见 [RFC 0259](../../docs/rfcs/0259-scoped-locals.md)，完整 C# 引用安全上下文尚未开放，见 [RFC 0258](../../docs/rfcs/0258-scoped-parameters.md)。
