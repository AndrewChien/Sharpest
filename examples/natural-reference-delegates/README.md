# 引用参数的自然合成委托

局部var可直接接收带in／ref／out参数的无捕获lambda或静态方法组，例如`var advance = (ref int item) => item += 1;`。相同完整签名共享合成委托类型；它仍是单个Copy函数指针，不分配包装对象。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/natural-reference-delegates/Program.sp
dotnet run --project src/Sharpest.Cli -c Release -- run examples/natural-reference-delegates/Program.sp --profile release -o artifacts/natural-reference-delegates.exe
```

成功时解释结果与原生退出码均为0。示例通过泛型Keep传递ref委托、使用out初始化拥有对象，并通过in方法组读取。匿名合成签名的单个形参名为arg，多个形参依次为arg1／arg2等；引用／借用返回仍须显式用户委托及必要BorrowedFrom契约。规则见 [RFC 0198](../../docs/rfcs/0198-natural-reference-delegates.md)。
