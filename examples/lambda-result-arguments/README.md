# lambda 实参的自然结果

示例直接使用 () => 7 和块体 return 选择 Func<int>，无须显式委托变量或 lambda 返回类型。Numeric 的两条返回先形成 int 公共结果，不能因为0可缩窄就选中 byte。Forward 保留开放泛型中 Read<T> 的选择，具体化为 int 后仍返回7。Make 返回一个唯一拥有的 Leaf，委托本身不产生包装分配。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/lambda-result-arguments/Program.sp
dotnet run --project src/Sharpest.Cli -c Release -- run examples/lambda-result-arguments/Program.sp --profile dev -o artifacts/lambda-result-arguments-dev.exe
dotnet run --project src/Sharpest.Cli -c Release -- run examples/lambda-result-arguments/Program.sp --profile release -o artifacts/lambda-result-arguments.exe
```

成功时解释结果与原生退出码均为0。候选必须提供相同的 lambda 形参上下文及按值返回模式，显式形参可先排除不匹配目标；不同上下文的完整体推断、自然函数类型和捕获尚未开放。规则见 [RFC 0191](../../docs/rfcs/0191-lambda-result-arguments.md)。
