# 方法组实参的委托签名筛选

示例直接将 static 方法组传给具有不同委托参数的重载。Seven 使 Pick 选择 Func<int>；Identity 从目标委托形参推断自身类型参数，Map 的外层类型参数则由另一个实参7提供。条件和 switch 的方法组分支沿用同一签名检查。

Read 的非泛型声明返回 bool，不适用于 Func<int,int>；匹配签名的泛型声明可在过滤后选中。Observe 按借用返回与普通 int 返回区分两个用户委托，选中 View 后继续执行 BorrowedFrom 来源检查，调用结束后原数组仍可读取。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/method-group-arguments/Program.sp
dotnet run --project src/Sharpest.Cli -c Release -- run examples/method-group-arguments/Program.sp --profile dev -o artifacts/method-group-arguments-dev.exe
dotnet run --project src/Sharpest.Cli -c Release -- run examples/method-group-arguments/Program.sp --profile release -o artifacts/method-group-arguments.exe
```

解释结果和原生退出码均为0。方法组保持无捕获函数指针表示，签名筛选不增加包装对象；适用范围及限制见 [RFC 0189](../../docs/rfcs/0189-method-group-arguments.md)。
