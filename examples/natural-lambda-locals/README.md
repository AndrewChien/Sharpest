# lambda 局部变量的自然委托类型

局部var直接接收lambda时，可从完整输入和自然结果确定Func／Action：`var add = (int value) => value + 1;`得到现有Func<int,int>，可复制或直接赋给显式Func变量。无参数的表达式体、块体和Action也支持；显式返回类型可为`new()`提供上下文。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/natural-lambda-locals/Program.sp
dotnet run --project src/Sharpest.Cli -c Release -- run examples/natural-lambda-locals/Program.sp --profile dev -o artifacts/natural-lambda-locals-dev.exe
dotnet run --project src/Sharpest.Cli -c Release -- run examples/natural-lambda-locals/Program.sp --profile release -o artifacts/natural-lambda-locals.exe
```

成功时解释结果与原生退出码均为0。仍使用单个Copy函数指针，拥有结果沿用确定性释放。输入须显式写类型，in／ref／out形参可按 [RFC 0198](../../docs/rfcs/0198-natural-reference-delegates.md) 合成委托，引用／借用返回继续使用有明确契约的用户委托；一般自然函数类型联合推断仍待扩展。规则见 [RFC 0195](../../docs/rfcs/0195-natural-lambda-locals.md)。
