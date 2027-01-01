# 自然函数类型参与泛型方法推断

对于`static T Keep<T>(T value) => value;`，可以直接传入完整lambda或静态方法组，如`Keep((int value) => value + 1)`、`Keep(Seven)`和`Keep(Same<int>)`。无需先声明Func局部变量，推断结果仍使用相同的Copy函数指针。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/natural-function-arguments/Program.sp
dotnet run --project src/Sharpest.Cli -c Release -- run examples/natural-function-arguments/Program.sp --profile release -o artifacts/natural-function-arguments.exe
```

成功时解释结果与原生退出码均为0。示例同时包含拥有值工厂，返回值按现有规则确定性释放。隐式lambda输入类型、缺少类型实参的方法组和没有自然结果的lambda不能凭空推断；已有明确委托目标的其他候选仍可使用上下文绑定。规则见 [RFC 0197](../../docs/rfcs/0197-natural-function-arguments.md)。
