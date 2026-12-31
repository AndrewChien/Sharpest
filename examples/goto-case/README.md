# switch 分支跳转

`Program.sp` 用 goto case 将短命令r转入read分支，再用goto default进入共同出口，成功退出0。沿用C#语法，选择表达式只在进入switch时求值一次，跳转不重新比较字符串。

在仓库根目录构建编译器后运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release --no-build -- check examples/goto-case/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- interpret examples/goto-case/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- run examples/goto-case/Program.sp --profile release
```

支持标量、枚举和字符串switch中的前向／后向分支跳转。目标必须是最近switch中已经声明的常量标签或default；跳转会结束当前分支和内层循环的作用域，按既有所有权规则释放资源。分支局部仍须显式大括号，一般goto标签尚未开放。模式标签与when见 [RFC 0112](../../docs/rfcs/0112-switch-label-patterns.md)；goto case只指向无when的常量标签，跳转不执行目标守卫。

详细契约见 [RFC 0111](../../docs/rfcs/0111-goto-case.md)。
