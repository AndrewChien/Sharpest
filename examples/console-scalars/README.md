# Console标量输出

[Program.sp](Program.sp) 直接输出整数、布尔和字符，不需要把它们先插值成拥有字符串。已有字符串重载继续以只读借用工作。

从仓库根目录已构建Release编译器后运行：

~~~powershell
dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll interpret examples/console-scalars/Scalars.spproj
dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll build examples/console-scalars/Scalars.spproj --profile release
& .\examples\console-scalars\bin\release\Scalars.exe
~~~

目标程序输出以下四行，正常退出0；interpret还会在最后打印既有入口结果行0：

~~~text
value=-42
max=18446744073709551615
True
中
~~~

直接重载包括int／uint／long／ulong／bool／char，窄整数和nint／nuint沿普通隐式转换调用。格式化固定为文化无关的十进制／True／False，整数使用最多20字节栈字节区，不请求临时Sharpest字符串。char拒绝孤立代理项，要输出emoji请使用合法字符串。浮点、对象与格式字符串重载仍未开放，完整契约见[RFC 0302](../../docs/rfcs/0302-console-scalar-output.md)。
