# uint64

使用 `ulong` 处理无符号 64 位计数器：先验证计数器回绕后的差值，再借用数组求最大读数，计算商与余数，最后检查完整的 20 位十进制格式化结果。

从仓库根目录运行：

~~~powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/uint64/Program.sp
dotnet run --project src/Sharpest.Cli -- run examples/uint64/Program.sp --profile release
~~~

成功时退出 `0`。解释命令打印返回值，原生程序通过退出码报告结果。

`ulong` 的值大小和对齐均为 8 B，支持全部位模式。普通算术按模 2^64 回绕，`checked` 检查无符号溢出；与一般有符号变量混合需要显式选择能表达意图的转换。数组、字符串及其句柄沿既有所有权规则计量，此示例不作为性能或总内存基准。

语言范围与原生生成见 [RFC 0243](../../docs/rfcs/0243-uint64.md)。
