# 读取剩余UTF-8文本

[Program.sp](Program.sp)使用System.IO.StreamReader读取当前位置之后的完整文本，再将已有UTF-8内容写入输出文件。目标为Windows x64；**程序会创建或截断输出文件**。

从仓库根目录执行：

~~~powershell
dotnet run --project src/Sharpest.Cli -- check examples/stream-reader-to-end/StreamReaderToEnd.spproj
dotnet run --project src/Sharpest.Cli -- build examples/stream-reader-to-end/StreamReaderToEnd.spproj --profile release -o artifacts/stream-reader-to-end.exe
.\artifacts\stream-reader-to-end.exe --read input.txt output.txt
.\artifacts\stream-reader-to-end.exe --try input.txt output.txt
.\artifacts\stream-reader-to-end.exe --after-line input.txt output.txt
.\artifacts\stream-reader-to-end.exe --try-after-line input.txt output.txt
~~~

--read／--try读取全部文本，--after-line／--try-after-line先读取并丢弃一行，再读取剩余文本。ReadLine消费CR、LF或CRLF；ReadToEnd保留之后的原始换行和内容，不把每行拆开重组。首次读取只跳过文件开头一份UTF-8 BOM，后续U+FEFF和NUL保持。输入必须为严格UTF-8，不自动识别其他编码或替换坏字节。

成功退出0，参数错误2；Try模式的预期IO／编码错误退出1，普通入口致命panic70。示例在完整读取成功后才打开输出，不发布编码错误之前的部分文本；输出写入失败仍可能留下部分文件，不提供回滚。同路径输出在读取器尚存活时由共享规则拒绝，避免截断来源。

ReadToEnd返回拥有型string，正常EOF及重复调用得到空string。TryReadToEnd失败也将out设为空string，须检查bool；它与TryReadLine共享持续失败状态。例程还核对成功后的重复EOF行为。using正常释放读取器及其FileStream；全段读取会保留完整剩余内容，内存并非固定4096 B，成本和限制见[RFC 0333](../../docs/rfcs/0333-synchronous-stream-reader.md)。

[consumer.rs](consumer.rs)核对原生程序的完整输出字节与退出码，包括跨块CRLF／UTF-8、保留换行、EOF、BOM、NUL和坏编码；这是短功能核对，不是Rust性能基准。手动执行：

~~~powershell
New-Item -ItemType Directory -Force artifacts/stream-reader-to-end-check | Out-Null
rustc --edition=2021 -C opt-level=1 examples/stream-reader-to-end/consumer.rs -o artifacts/stream-reader-to-end-check/consumer.exe
.\artifacts\stream-reader-to-end-check\consumer.exe (Resolve-Path artifacts/stream-reader-to-end.exe) (Resolve-Path artifacts/stream-reader-to-end-check)
~~~

成功输出ok；原始结果和二进制保存在忽略的artifacts下。
