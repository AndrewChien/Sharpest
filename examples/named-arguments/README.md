# 用户方法具名实参

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- build examples/named-arguments/Program.sp --profile release -o artifacts/named-arguments.exe
./artifacts/named-arguments.exe
```

示例验证反序命名的实参按源码顺序求值，调用按形参位置传递，并演示泛型推断和 `output:out var result`。检查结果为7，成功退出码为0。

用户静态／实例方法、泛型方法及 in/ref/out 支持具名实参；方法的每个形参仍须提供。乱序具名实参之后只能继续具名。普通方法默认参数、普通 struct 构造函数的具名参数和重载解析尚未开放；记录位置构造沿用已有具名／可选参数规则。完整范围见 [RFC 0090](../../docs/rfcs/0090-named-user-arguments.md)。
