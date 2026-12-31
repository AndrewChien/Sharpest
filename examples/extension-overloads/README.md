# 扩展方法重载

Counter.Add 根据 int／bool 实参分别选择 this ref／this in 扩展，前者修改接收者，后者只读。Rank 展示泛型与非泛型重载及开放模板目标保持；Transfer 展示选定重载后转交拥有对象。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/extension-overloads/Program.sp --profile release
```

成功退出码为 0。扩展与静态形式共用函数；接收者只求值一次。接收者形状、命名空间回退和上下文推断仍有明确边界，见 [RFC 0160](../../docs/rfcs/0160-extension-method-overloads.md)；基础声明和查找见 [RFC 0119](../../docs/rfcs/0119-extension-methods.md)。
