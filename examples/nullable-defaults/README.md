# 可空默认值

示例展示显式可空值的零实参、显式／具名默认实参、泛型调用与接收者求值顺序。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/nullable-defaults/Program.sp --profile release -o artifacts/nullable-defaults.exe
```

成功退出码为 0。present 非空时 Count 仍执行，因此两次带实参调用使 calls 成为 2；missing 的零实参结果为 0。Change 通过 ref 修改 mutable 后，GetValueOrDefault 从已保存的位置读取新值 7。泛型 where T:struct 使用显式 fallback，不假定所有结构都有合法 default(T)。

需要仅在空分支执行默认表达式时，使用惰性 ??。拥有负载的消费、地址保护及默认值有效性见 [RFC 0184](../../docs/rfcs/0184-nullable-get-value-or-default.md)。
