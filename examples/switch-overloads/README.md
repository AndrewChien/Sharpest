# switch 表达式参与重载选择

First 与 Second 没有自然公共类型，但都能隐式转成 int。Pick 可以直接从 switch 实参选中 int 重载，无须先声明目标类型局部。示例同时展示逐分支常量到 byte 的转换、元组元素中的 switch、从另一个实参推断泛型目标，以及数组分支到 ReadOnlySpan 的借用；调用结束后原数组仍可读取。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/switch-overloads/Program.sp
dotnet run --project src/Sharpest.Cli -c Release -- run examples/switch-overloads/Program.sp --profile dev -o artifacts/switch-overloads-dev.exe
dotnet run --project src/Sharpest.Cli -c Release -- run examples/switch-overloads/Program.sp --profile release -o artifacts/switch-overloads.exe
```

解释结果和原生退出码均为0。没有自然类型的 switch 不能单独给 Select<T> 推断 T，示例由第二个实参0提供 int。候选适用性和选择不改变模式穷尽、作用域、所有权或借用约束，完整边界见 [RFC 0188](../../docs/rfcs/0188-switch-overloads.md)。
