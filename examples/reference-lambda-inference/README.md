# 引用返回 lambda 的泛型结果推断

`Keep((ref int item) => ref item)` 从引用位置推断结果类型 int，返回的单个函数指针可直接修改原变量。`Read` 从块体中的 `return ref item;` 推断只读引用结果，不要求写显式 lambda 返回类型或调用类型实参。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/reference-lambda-inference/Program.sp
dotnet run --project src/Sharpest.Cli -c Release -- run examples/reference-lambda-inference/Program.sp --profile dev -o artifacts/reference-lambda-inference-dev.exe
dotnet run --project src/Sharpest.Cli -c Release -- run examples/reference-lambda-inference/Program.sp --profile release -o artifacts/reference-lambda-inference.exe
```

成功时解释结果与原生退出码均为0。引用结果必须精确匹配类型，保留可写性、生命周期与 `BorrowedFrom` 检查。共同体只在输入及引用返回模式一致时绑定一次；不同上下文的完整联合推断仍待扩展。规则见 [RFC 0194](../../docs/rfcs/0194-reference-lambda-inference.md)。
