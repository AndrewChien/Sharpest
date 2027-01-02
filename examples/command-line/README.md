# 程序命令行参数

[Program.sp](Program.sp) 使用 static int Main(string[] args) 读取用户参数，排除可执行文件路径。示例返回输入字符串的 UTF-8 字节数；没有参数返回0，参数形状不符返回64。

在仓库根目录已构建 Release 编译器后运行：

~~~powershell
# 参考执行器打印8，驱动退出0。
dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll interpret examples/command-line/Program.sp -- --byte-length 'A中😀'

# 基础项目读取同一份源码；原生目标退出码为8。
dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll run examples/command-line/ArgumentBytes.spproj --profile release -- --byte-length 'A中😀'

# 目标参数中的空字符串保留，参考执行器打印0。
dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll interpret examples/command-line/Program.sp -- --byte-length ''
~~~

--之前是驱动的源码／项目和选项，之后全部按目标参数透传。--本身不进入args，后续再出现的--仍是普通参数。Sharpest string 按UTF-8表示，使用ByteLength；A、中文字符及补充平面字符分别占1、3、4字节。args是拥有数组，正常返回由已有清理机制释放，移动、覆盖与借用遵循普通语言规则。

入口签名、CLI、严格编码和Windows边界见[RFC 0300](../../docs/rfcs/0300-command-line-arguments.md)。
