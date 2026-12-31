# 构造函数的借用与输出参数

Row 通过 in 借用已有数组建立只读视图，调用者保留数组拥有权；读取结束后可以再次修改输入。Advance 的 ref 参数更新调用者位置，out 参数返回原值，具名实参保持源码求值顺序。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/constructor-references/Program.sp --profile release
```

成功退出码为0。把 input 的写入移动到 row 的最后一次读取之前会产生借用冲突。完整语义与边界见 [RFC 0153](../../docs/rfcs/0153-constructor-reference-parameters.md)。
