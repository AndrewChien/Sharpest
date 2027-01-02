# 顶层语句示例

Program.sp直接执行顶层语句，通过隐式拥有string[] args读取程序参数，并在声明前调用无捕获局部函数。无需手写Program或Main；return 0正常结束程序。完整契约见[RFC 0306](../../docs/rfcs/0306-top-level-statements.md)。

从仓库根目录执行（编译器已按[使用指南](../../docs/使用指南.md#环境与构建)构建）：

~~~powershell
dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll check examples/top-level/TopLevel.spproj
dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll interpret examples/top-level/TopLevel.spproj -- '中😀'
dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll run examples/top-level/TopLevel.spproj --profile release -- '中😀'
~~~

目标标准输出为：

~~~text
Hello, Sharpest!
1
中😀
~~~

目标正常退出0。interpret沿原规则另打印入口结果行0；run会先输出驱动构建提示。源码后缀保持.sp，模板命令new console仍生成显式Main样式，两种入口都可使用。
