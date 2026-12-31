# 常量只读视图

`Program.sp` 返回常量整数表、纯 Copy 记录表和静态表的切片，同时演示动态 ReadOnlySpan 和可写 Span 的函数内栈构造。成功退出 0。

在仓库根目录运行：

```powershell
dotnet build src/Sharpest.Cli/Sharpest.Cli.csproj -c Release --no-restore
dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll check examples/static-readonly-span/Program.sp
dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll interpret examples/static-readonly-span/Program.sp
dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll build examples/static-readonly-span/Program.sp --profile release -o artifacts/static-readonly-span-example.exe
./artifacts/static-readonly-span-example.exe
```

没有展开项的纯常量 ReadOnlySpan 内容进入静态只读数据区，省去元素栈缓冲区的运行时构造，并允许安全返回。动态值、用户构造函数和展开项继续正常求值；非空动态栈结果和可写 Span 仍不能返回。纯聚合静态返回按 Sharpest 的来源证明判定，C# 对相同返回位置的限制可能更严格。

完整布局、支持范围和资源成本见 [RFC 0136](../../docs/rfcs/0136-static-readonly-span-data.md)，小型真实目标文件对照见 [Rust 查表对照](../../benchmarks/static-readonly-span/README.md)。
