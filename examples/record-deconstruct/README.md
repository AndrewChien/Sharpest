# 显式记录位置解构

Point 的完整双输出 Deconstruct 取代默认的属性读出，三输出重载继续独立选择。Pair<T> 展示按泛型原始声明抑制合成入口；接口位置查询使用接口名称，直接位置查询使用用户方法的输出名称。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/record-deconstruct/Program.sp --profile release
```

成功退出码为 0。完整位置声明需要 public 实例 void 方法及全部 out 参数，仍须通过只读、所有权和输出初始化检查。见 [RFC 0165](../../docs/rfcs/0165-explicit-record-deconstruct.md) 和[记录重载规则](../../docs/rfcs/0164-record-method-overloads.md)。
