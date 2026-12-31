# 可空合并的隐式转换

示例检查 byte? 与 int／int? 右侧的结果类型、右侧惰性求值、元组字面量整数提升，以及静态接口转换参与的泛型合并。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/coalesce-conversions/Program.sp --profile release -o artifacts/coalesce-conversions.exe
```

成功退出码为0。present 非空时不会调用 Next，missing 为空时仅调用一次。元组右侧的 wide 是 int 变量，因此结果为 (int,int)，不尝试把它窄化到 byte。

泛型 Resolve 的开放定义选择 byte 负载到 T 的接口 implicit 转换，只有左侧非空时调用；空左侧直接取得 fallback。结果选择、转换优先级、所有权及当前范围见 [RFC 0183](../../docs/rfcs/0183-coalesce-conversions.md)。
