# 内联输出声明

`Program.sp` 演示 `out var`、显式类型声明、Copy 丢弃和拥有集合丢弃。命名输出可供后续语句使用；未保存的拥有输出在完整表达式结束时释放。成功退出码为0。

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- build examples/output-declarations/Program.sp --profile release -o artifacts/output-declarations.exe
./artifacts/output-declarations.exe
```

所有正常返回路径都必须初始化输出，返回 false 也不例外。被短路跳过的声明不能读取；借用视图句柄输出尚未开放。作用域、循环重入及丢弃规则见 [RFC 0079](../../docs/rfcs/0079-output-declarations.md)。
