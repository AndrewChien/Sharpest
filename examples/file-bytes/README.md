# 文件字节复制

[Program.sp](Program.sp)读取一个文件的完整字节，再创建或截断目标文件并写入相同内容。使用内建System.IO.File，不需要附加.sp库或在用户代码中声明unsafe。目标为Windows x64。

从仓库根目录运行，两个路径分别是输入和输出；程序会覆盖输出文件：

~~~powershell
dotnet run --project src/Sharpest.Cli -c Release -- check examples/file-bytes/FileBytes.spproj
dotnet run --project src/Sharpest.Cli -c Release -- run examples/file-bytes/FileBytes.spproj --profile release -o artifacts/file-bytes.exe -- input.bin output.bin
~~~

也可以先构建，再直接调用生成的EXE：

~~~powershell
dotnet run --project src/Sharpest.Cli -c Release -- build examples/file-bytes/FileBytes.spproj --profile release -o artifacts/file-bytes.exe
.\artifacts\file-bytes.exe '来源 中😀.bin' '目标.bin'
.\artifacts\file-bytes.exe --try 'missing.bin' 'output.bin'
~~~

默认模式使用ReadAllBytes／WriteAllBytes：成功退出0，文件操作失败panic70。加--try使用Sharpest扩展TryReadAllBytes／TryWriteAllBytes，失败正常退出1；参数数量错误退出2。程序不输出文件内容。写入失败可能已经创建、截断或部分修改目标，不提供回滚。

读取返回独立拥有byte[]，写入以ReadOnlySpan<byte>借用该数组，正常退出自动释放；路径也是只读借用。内部以严格UTF-16路径调用Win32，支持中文、非BMP和空格，拒绝空路径及嵌入NUL。当前读取上限为2147483647字节，OOM仍是致命错误；需要流式处理时见[file-stream](../file-stream/README.md)，异步文件API尚未开放。详见[RFC 0330](../../docs/rfcs/0330-file-bytes.md)。

[consumer.rs](consumer.rs)使用Rust std::fs创建测试输入，再调用已构建Sharpest EXE并核对完整字节、空文件、覆盖截断、同路径读后写、Unicode路径、Try失败及panic退出。输入、输出和编译产物应放在忽略的artifacts下：

~~~powershell
New-Item -ItemType Directory -Force artifacts/file-bytes-check | Out-Null
rustc --edition=2021 -C opt-level=1 examples/file-bytes/consumer.rs -o artifacts/file-bytes-check/consumer.exe
.\artifacts\file-bytes-check\consumer.exe (Resolve-Path artifacts/file-bytes.exe) (Resolve-Path artifacts/file-bytes-check)
~~~

成功输出ok。这是限量功能核对，不是Rust性能比较。Rust不是普通Sharpest构建的依赖。
