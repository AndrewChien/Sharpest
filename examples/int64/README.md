# int64

使用 C# 的 `long` 累加 32 位无符号读数。`ReadOnlySpan<uint>` 借用输入，`checked` 检查 64 位加法，`Math.DivRem` 返回内嵌商／余数，十进制插值保留完整数值。

从仓库根目录运行：

~~~powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/int64/Program.sp
dotnet run --project src/Sharpest.Cli -- run examples/int64/Program.sp --profile release
~~~

程序检查 `8589934592:2863311530:2`，成功时退出 0。解释命令打印返回值，原生程序通过退出码报告结果。

`long` 的值布局为 8 B／align 8；`uint` 到 `long` 保留无符号数学值。普通加减乘回绕，`checked` 在溢出时 panic。数组、字符串及其句柄沿既有所有权规则计量，此示例不作为性能或总内存基准。

语言范围与生成规则见 [RFC 0242](../../docs/rfcs/0242-int64.md)。
