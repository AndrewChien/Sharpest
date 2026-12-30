# do/while 循环

`Program.sp` 用十进制位数说明至少执行一次的循环：输入0仍有一位。另检查 continue 到达尾部条件，以及循环体初始化的变量可在循环后读取。成功返回0。

先在仓库根目录完成编译器的 Release 构建，再执行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release --no-build -- check examples/do-while/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- interpret examples/do-while/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- run examples/do-while/Program.sp --profile release
```

`interpret` 打印0；原生程序成功退出码为0。循环条件要求 bool，continue 检查条件，break／return 离开循环时跳过条件；循环体及条件的拥有资源仍按作用域和完整表达式清理。详细契约见 [RFC 0104](../../docs/rfcs/0104-do-while.md)。
