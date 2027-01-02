# 基础控制台输出

[Program.sp](Program.sp) 在无参数时打印一行问候，有参数时逐行打印每个用户参数。Console.Write／WriteLine只读借用string，参数数组继续沿普通拥有值规则清理。空字符串参数也会产生一个空行。

从仓库根目录已构建Release编译器后运行：

~~~powershell
# 默认问候后附参考执行器原有的结果行0。
dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll interpret examples/console-output/Hello.spproj

# 先构建再直接执行，stdout只包含目标程序输出。
dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll build examples/console-output/Hello.spproj --profile release
& .\examples\console-output\bin\release\Hello.exe 'A中😀' '' 'tail'
~~~

直接运行的目标依次打印A中😀、空行、tail，正常退出0。原生管道／文件输出为无BOM UTF-8，保留显式NUL；Windows控制台走UTF-16 API以正确显示Unicode。WriteLine追加CRLF。

使用run也可构建并运行，但stdout会先出现驱动原有的构建提示。数值等Console重载尚未开放，可使用已有字符串插值。完整契约、固定栈转码区和测试边界见[RFC 0301](../../docs/rfcs/0301-console-output.md)。
