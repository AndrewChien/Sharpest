# 按行读取UTF-8文件

[Program.sp](Program.sp)使用System.IO.StreamReader逐行读取严格UTF-8文本，通过FileStream把每行写出并追加LF。它将CR、LF、CRLF统一为LF，最后一行也输出LF，空文件保持为空；这是示例转换行为，ReadLine本身不返回分隔符。

目标为Windows x64。从仓库根目录执行，两个路径分别是输入和输出；**程序会创建或截断输出文件**：

~~~powershell
dotnet run --project src/Sharpest.Cli -c Release -- check examples/stream-reader/StreamReader.spproj
dotnet run --project src/Sharpest.Cli -c Release -- run examples/stream-reader/StreamReader.spproj --profile release -o artifacts/stream-reader.exe -- input.txt output.txt
~~~

也可先构建，再直接调用：

~~~powershell
dotnet run --project src/Sharpest.Cli -c Release -- build examples/stream-reader/StreamReader.spproj --profile release -o artifacts/stream-reader.exe
.\artifacts\stream-reader.exe '来源 中😀.txt' '目标.txt'
.\artifacts\stream-reader.exe --try 'missing.txt' 'output.txt'
~~~

成功退出0，参数错误退出2；默认模式的IO／UTF-8错误panic70，--try使用TryOpen／TryReadLine／TryWrite，预期错误正常退出1。错误发生前可能已经写入完整的前几行或部分目标内容，不提供回滚。同路径作为两个参数时输出打开被共享规则拒绝，避免截断来源。

ReadLine返回string?，空行是有值的空字符串，EOF是null。读取跳过开头一份UTF-8 BOM，不自动识别其他编码或替换坏字节。using正常释放读取器及其拥有的FileStream；显式Dispose会消费资源，之后不能继续访问。

读取窗口为4096 B；短行直接生成拥有字符串，跨窗口长行使用可复用工作区。每行仍有结果成本，长行可能增长工作区并复制到最终结果，内存并非固定4096 B。程序不保留先前各行，也不先读取完整文件。完整接口、错误状态和成本见[RFC 0333](../../docs/rfcs/0333-synchronous-stream-reader.md)。

[consumer.rs](consumer.rs)核对空／短／Unicode／NUL／BOM、CR／LF／CRLF、4096 B边界、多字节跨块、长行、坏编码及Try／panic退出。输入输出及编译产物进入忽略的artifacts：

~~~powershell
New-Item -ItemType Directory -Force artifacts/stream-reader-check | Out-Null
rustc --edition=2021 -C opt-level=1 examples/stream-reader/consumer.rs -o artifacts/stream-reader-check/consumer.exe
.\artifacts\stream-reader-check\consumer.exe (Resolve-Path artifacts/stream-reader.exe) (Resolve-Path artifacts/stream-reader-check)
~~~

成功输出ok。这是限量功能核对，不是Rust性能基准；Rust不是普通Sharpest构建的依赖。
