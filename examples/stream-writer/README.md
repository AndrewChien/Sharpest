# UTF-8缓冲文件写入

[Program.sp](Program.sp)使用System.IO.StreamWriter把参数文本写入文件，再追加CRLF及包含NUL的固定尾部tail\0end。目标为Windows x64；这是字节内容示例，文件可能不适合直接作为普通文本查看。

从仓库根目录执行；**--write／--try会创建或截断目标，--append／--try-append会追加**：

~~~powershell
dotnet run --project src/Sharpest.Cli -c Release -- check examples/stream-writer/StreamWriter.spproj
dotnet run --project src/Sharpest.Cli -c Release -- run examples/stream-writer/StreamWriter.spproj --profile release -o artifacts/stream-writer.exe -- --write output.txt '第一条 中😀'
~~~

也可先构建，再直接调用：

~~~powershell
dotnet run --project src/Sharpest.Cli -c Release -- build examples/stream-writer/StreamWriter.spproj --profile release -o artifacts/stream-writer.exe
.\artifacts\stream-writer.exe --write '输出 中😀.txt' '第一条'
.\artifacts\stream-writer.exe --append '输出 中😀.txt' '追加'
.\artifacts\stream-writer.exe --try 'missing/output.txt' '预期失败'
~~~

成功退出0，参数错误2；普通模式的IO错误panic70，Try模式的预期错误正常退出1。普通模式通过using的释放钩子刷新窗口；Try模式在返回成功前显式检查TryFlush。TryWrite成功可能仍有内容留在缓冲区，不能替代TryFlush的最终检查。失败可能已有部分文件效果，不提供回滚。

写入借用已有UTF-8字符串，不自动添加BOM或换行；示例调用WriteLine才追加CRLF。字符串本身的U+FEFF和NUL保留。每个写入器有4096 B窗口，短文本合并、大块直接写出；正常清理刷新并关闭文件。路径、流和缓冲区仍有实际分配成本，Flush不保证掉电持久化。完整契约见[RFC 0334](../../docs/rfcs/0334-synchronous-stream-writer.md)。

[consumer.rs](consumer.rs)核对空／Unicode／内容BOM、4095／4096／4097 B边界、长文本、覆盖截断、已有任意字节前缀上的追加、新建追加目标及路径错误。产物和临时文件进入忽略的artifacts：

~~~powershell
New-Item -ItemType Directory -Force artifacts/stream-writer-check | Out-Null
rustc --edition=2021 -C opt-level=1 examples/stream-writer/consumer.rs -o artifacts/stream-writer-check/consumer.exe
.\artifacts\stream-writer-check\consumer.exe (Resolve-Path artifacts/stream-writer.exe) (Resolve-Path artifacts/stream-writer-check)
~~~

成功输出ok。这是限量功能核对，不是Rust性能基准；Rust不是普通Sharpest构建的依赖。
