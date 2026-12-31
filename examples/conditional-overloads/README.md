# 条件表达式参与重载选择

First 与 Second 都能隐式转为 int，它们之间没有自然公共类型。Pick 的 int 候选接受两个分支，bool 和元组候选不适用；不再要求先保存到显式 int 局部。条件嵌套在元组实参中时，仍按对应元素目标检查转换。

Forward 的开放泛型体通过 static abstract 转换约束选择 int 重载，具体化保持这个选择。Read 的条件分支是数组，选定 ReadOnlySpan 参数后分别建立借用；调用结束后 first 仍可读取。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/conditional-overloads/Program.sp
dotnet run --project src/Sharpest.Cli -c Release -- run examples/conditional-overloads/Program.sp --profile dev -o artifacts/conditional-overloads-dev.exe
dotnet run --project src/Sharpest.Cli -c Release -- run examples/conditional-overloads/Program.sp --profile release -o artifacts/conditional-overloads.exe
```

解释结果和原生退出码均为 0。选中分支才执行构造和转换，条件只求一次。自然类型优先、歧义、泛型推断及尚未支持的完整上下文范围见 [RFC 0186](../../docs/rfcs/0186-conditional-overloads.md)。
