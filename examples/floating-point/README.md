# floating-point

借用 `float` 采样数组，用 `double` 累加并计算平均值，再检查 float 舍入、checked 整数转换、负零、NaN、浮点模式分类、可空负载捕获和浮点余数。

从仓库根目录运行：

~~~powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/floating-point/Program.sp
dotnet run --project src/Sharpest.Cli -- run examples/floating-point/Program.sp --profile release
~~~

成功时退出 `0`。解释命令打印返回值，原生程序通过退出码报告结果。

`float` 为 4 B／align 4，`double` 为 8 B／align 8。普通浮点运算遵循对应精度的 IEEE 行为，checked 浮点算术仍可产生无穷或 NaN；checked 浮点到整数转换会检查范围。编译器不默认启用 fast-math、重结合或乘加收缩。

本例验证当前 Windows x64 目标的语义与原生执行，不作为 Rust 性能／内存对照。浮点模式支持 NaN 常量、关系／逻辑组合、switch 与可空负载捕获，分类函数显式覆盖 NaN；正负零在模式中相等，输入和捕获仍保留符号。模式契约见 [RFC 0246](../../docs/rfcs/0246-floating-patterns.md)。格式化和更广数学库仍待实现，数值基础见 [RFC 0245](../../docs/rfcs/0245-floating-point.md)。
