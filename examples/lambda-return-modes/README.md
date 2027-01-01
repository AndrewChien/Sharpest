# lambda 按值与引用返回模式筛选

`Keep` 与 `Read` 各有按值返回和引用返回两个委托重载。`=> ref item` 或 `return ref item;` 先排除按值目标；`return item;` 先排除引用目标，再按共同输入绑定一次函数体并推断结果类型。嵌套局部函数中的 `return` 不影响外层模式。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/lambda-return-modes/Program.sp
dotnet run --project src/Sharpest.Cli -c Release -- run examples/lambda-return-modes/Program.sp --profile dev -o artifacts/lambda-return-modes-dev.exe
dotnet run --project src/Sharpest.Cli -c Release -- run examples/lambda-return-modes/Program.sp --profile release -o artifacts/lambda-return-modes.exe
```

成功时解释结果与原生退出码均为0。筛选只检查当前lambda的返回写法，实际体继续接受类型、控制流、所有权及借用来源检查。没有外层return的块体不凭空提供模式证据；`ref` 与 `ref readonly` 的剩余歧义仍需其他依据消除。规则见 [RFC 0194](../../docs/rfcs/0194-reference-lambda-inference.md#按返回写法过滤候选)。
