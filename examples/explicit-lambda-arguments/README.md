# 显式返回类型的 lambda 实参

示例使用已有 C# 语法 `int () => 7`，让返回类型参与候选委托签名筛选。Pick 选择 Func<int>；Map 从另一个实参推断外层泛型参数后，再按 lambda 签名筛选。条件和 switch 的分支复用相同规则。

First 与 Second 是两个签名相同的名义委托，lambda 本身不区分它们；Choose 由另一个实参0到 int 的恒等转换选中。签名筛选不绑定候选函数体，选定后只生成实际 lambda 函数。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/explicit-lambda-arguments/Program.sp
dotnet run --project src/Sharpest.Cli -c Release -- run examples/explicit-lambda-arguments/Program.sp --profile dev -o artifacts/explicit-lambda-arguments-dev.exe
dotnet run --project src/Sharpest.Cli -c Release -- run examples/explicit-lambda-arguments/Program.sp --profile release -o artifacts/explicit-lambda-arguments.exe
```

成功时解释结果及原生退出码均为0。普通／static 无捕获表达式体和块体、void、拥有结果及用户委托的借用／引用返回沿已有规则检查；不产生委托包装对象。完整返回体推断排序和自然函数类型仍未开放，范围见 [RFC 0190](../../docs/rfcs/0190-explicit-lambda-arguments.md)。
