# UTF-8文本文件复制

[Program.sp](Program.sp)使用System.IO.File.ReadAllText／WriteAllText读取并重写严格UTF-8文本，目标为Windows x64。它读取完整内容；需要固定数据窗口时见[file-stream](../file-stream/README.md)。

从仓库根目录运行，两个路径分别是输入和输出；**程序会创建或截断输出文件**：

~~~powershell
dotnet run --project src/Sharpest.Cli -c Release -- check examples/file-text/FileText.spproj
dotnet run --project src/Sharpest.Cli -c Release -- run examples/file-text/FileText.spproj --profile release -o artifacts/file-text.exe -- input.txt output.txt
~~~

也可先构建，再直接执行：

~~~powershell
dotnet run --project src/Sharpest.Cli -c Release -- build examples/file-text/FileText.spproj --profile release -o artifacts/file-text.exe
.\artifacts\file-text.exe '来源 中😀.txt' '目标.txt'
.\artifacts\file-text.exe --try 'missing.txt' 'output.txt'
~~~

成功退出0。默认模式读取／写入失败或非法UTF-8时panic70；--try使用Sharpest扩展TryReadAllText／TryWriteAllText，预期失败正常退出1。参数错误退出2，不输出文本内容。写入失败可能已修改目标，不提供回滚。

读取跳过最开头一份UTF-8 BOM；写入不自动添加BOM，保留其余文本字节、NUL及换行。字符串本身以U+FEFF开头时，该字符仍作为内容写出。UTF-16／UTF-32不自动识别或转码，非法UTF-8不替换。读取成功后直接接管文件内容缓冲区，不再复制整份字符串；路径转换仍有临时数组成本。完整契约见[RFC 0332](../../docs/rfcs/0332-utf8-file-text.md)。

[consumer.rs](consumer.rs)以Rust严格UTF-8验证和显式跳过一份BOM得到期望内容，核对空文件、Unicode／NUL／换行、BOM、非法编码、截断、同路径及Try／panic退出。编译与临时文件进入忽略的artifacts：

~~~powershell
New-Item -ItemType Directory -Force artifacts/file-text-check | Out-Null
rustc --edition=2021 -C opt-level=1 examples/file-text/consumer.rs -o artifacts/file-text-check/consumer.exe
.\artifacts\file-text-check\consumer.exe (Resolve-Path artifacts/file-text.exe) (Resolve-Path artifacts/file-text-check)
~~~

成功输出ok。这是限量功能核对，不是Rust性能基准；Rust不是普通Sharpest构建的依赖。
