# 无捕获普通局部函数

局部辅助函数可以省略static。示例组合局部常量、递归、拥有值返回、从声明块返回的委托，以及泛型外层中的局部泛型函数。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/noncapturing-local-functions/Program.sp
dotnet run --project src/Sharpest.Cli -c Release -- run examples/noncapturing-local-functions/Program.sp --profile release -o artifacts/noncapturing-local-functions.exe
```

成功时解释结果与原生退出码均为0。MakeAdder中的Add读取编译期Offset，返回的Func不保存运行时环境；Leaf是本来需要分配和释放的拥有负载。普通及显式static局部函数沿同一原生函数路径降低。

普通局部、参数和this仍须显式传入。显式static局部函数、lambda及匿名方法不能引用边界外普通局部函数，即使目标没有捕获；在边界内声明的普通局部函数可以调用。完整范围见[RFC 0203](../../docs/rfcs/0203-noncapturing-local-functions.md)。
