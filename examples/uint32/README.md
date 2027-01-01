# uint32

使用既有 C# 语法处理超出 int.MaxValue 的 32 位无符号数据：数组保存读数，ReadOnlySpan 借用输入，Math.Max 求最大值，Math.DivRem 返回内嵌商／余数，插值输出完整十进制数值。

从仓库根目录运行：

~~~powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/uint32/Program.sp
dotnet run --project src/Sharpest.Cli -- run examples/uint32/Program.sp --profile release
~~~

程序检查字符串 4294967295:1431655765:0，成功时退出 0。解释命令打印返回值；原生程序通过退出码报告结果。

uint 的值布局为 4 B／align 4，普通算术回绕，checked 检查无符号边界。与一般 int 变量混合算术提升为 long，见 [64 位示例](../int64/README.md)。数组、字符串的分配及句柄另按既有所有权规则计量；此示例不作为性能或总内存基准。

语言范围与原生生成见 [RFC 0241](../../docs/rfcs/0241-uint32.md)。
