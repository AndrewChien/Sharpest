# 标准输出与标准错误

[Program.sp](Program.sp)把业务结果写到stdout，把诊断写到stderr。Console.Out／Error返回可保存和复制的Sharpest.IO.ConsoleWriter句柄，支持现有字符串、整数、bool和char输出。

从仓库根目录已构建Release编译器后运行：

~~~powershell
dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll interpret examples/console-streams/Streams.spproj

dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll build examples/console-streams/Streams.spproj --profile release
& .\examples\console-streams\bin\release\Streams.exe
~~~

直接运行EXE，stdout为以下一行，退出码0：

~~~text
result=42
~~~

stderr独立写出以下一行：

~~~text
diagnostic: 中😀, code=7
~~~

两条流都以CRLF结束。终端可能把它们显示在一起，不承诺跨流观察顺序。interpret另外向stdout打印入口结果行0；run保留stdout构建提示，需要纯业务输出时先build再直接执行。

句柄布局为1字节，复制它不会创建Sharpest堆对象；输出共用UTF-8写入及固定栈格式化。它当前不实现BCL的System.IO.TextWriter，完整继承／虚方法协议、SetOut／SetError、Close／Dispose等接口尚未开放。完整契约见[RFC 0303](../../docs/rfcs/0303-console-error-streams.md)。
