# native-integers

使用 `nint/nuint` 表示随目标位宽变化的整数。本例先检查当前 Windows x64 目标的 8 B 宽度，计算无符号计数器回绕后的差值，再借用偏移量数组进行 checked 求和，最后检查完整范围的十进制插值。

从仓库根目录运行：

~~~powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/native-integers/Program.sp
dotnet run --project src/Sharpest.Cli -- run examples/native-integers/Program.sp --profile release
~~~

成功时退出 `0`。解释命令打印返回值，原生程序通过退出码报告结果。

当前目标下，`nint` 与 `nuint` 的布局均为 8 B／align 8，分别使用有符号和无符号 64 位运算。它们与 `long/ulong` 保持独立的语言类型身份；`nint` 可隐式转 `long`，`nuint` 可隐式转 `ulong`，反方向需要显式转换。`System.IntPtr/UIntPtr` 类型拼写映射到对应类型，本例不使用原始指针或指针运算。

该示例验证语义与执行，不作为运行性能、总内存或编译速度基准。完整范围与常量规则见 [RFC 0244](../../docs/rfcs/0244-native-integers.md)。
