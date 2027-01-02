# 按行读取标准输入

[Program.sp](Program.sp)逐行回显输入到stdout，并把总行数写到stderr。Console.ReadLine返回拥有型string?；空行是空字符串，EOF是null，CR／LF／CRLF不进入内容。最后一行没有换行也会回显。

从仓库根目录已构建Release编译器后运行：

~~~powershell
dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll build examples/console-input/Input.spproj --profile release

New-Item -ItemType Directory -Force artifacts/console-input | Out-Null
[IO.File]::WriteAllText((Join-Path $PWD 'artifacts/console-input/input.txt'), "first`n中😀`n", [Text.UTF8Encoding]::new($false))
cmd /d /c ".\examples\console-input\bin\release\Input.exe < artifacts\console-input\input.txt"
~~~

这个例子通过文件重定向传入明确的UTF-8字节。stdout输出以下两行，程序退出0：

~~~text
first
中😀
~~~

stderr独立输出lines=2。也可以对解释器使用同一份输入；它额外在stdout打印入口结果行0：

~~~powershell
cmd /d /c "dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll interpret examples/console-input/Input.spproj < artifacts\console-input\input.txt"
~~~

直接运行而不重定向时同步等待控制台输入，可输入多行并用Ctrl+Z结束。重定向输入必须是合法UTF-8；保留NUL和U+FEFF，不猜测编码或替换非法序列，失败panic70。完整控制台键盘协议和视觉显示尚未验收。

原生模块使用固定4KiB输入窗口，非空返回行接管按需增长的字符串缓冲区，按普通所有权规则释放。Console.In、SetIn、ReadKey及异步输入尚未开放。详细编码、容量和单线程读取边界见[RFC 0304](../../docs/rfcs/0304-console-line-input.md)。
