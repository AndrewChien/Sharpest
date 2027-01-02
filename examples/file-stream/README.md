# 同步流式文件复制

[Program.sp](Program.sp)以System.IO.FileStream打开输入和输出，用4096 B的stackalloc缓冲区循环复制。使用TryOpen／TryRead／TryWrite处理预期IO失败，using负责正常路径的句柄与流对象释放。目标为Windows x64，不需要在用户代码中声明unsafe。

从仓库根目录运行，两个路径分别是输入和输出；**程序会创建或截断输出文件**：

~~~powershell
dotnet run --project src/Sharpest.Cli -c Release -- check examples/file-stream/FileStream.spproj
dotnet run --project src/Sharpest.Cli -c Release -- run examples/file-stream/FileStream.spproj --profile release -o artifacts/file-stream.exe -- input.bin output.bin
~~~

也可先构建，再直接执行：

~~~powershell
dotnet run --project src/Sharpest.Cli -c Release -- build examples/file-stream/FileStream.spproj --profile release -o artifacts/file-stream.exe
.\artifacts\file-stream.exe '来源 中😀.bin' '目标.bin'
~~~

成功退出0，文件操作失败正常退出1，参数数量错误退出2，不输出文件内容。写入失败可能保留部分结果，不保证回滚。输入使用FileShare.Read，输出独占；同一文件作为两个参数时打开输出失败，避免先截断来源。

调用者数据窗口固定为4096 B，不按文件长度分配完整数组。每个流仍有class分配，路径转换仍有临时数组；OS页缓存、RSS及总分配不承诺固定。流支持64位位置，单次Span仍受现有32位长度限制。完整模式、定位、Append边界和资源消费契约见[RFC 0331](../../docs/rfcs/0331-synchronous-file-streams.md)，需要一次读取完整数组时见[file-bytes](../file-bytes/README.md)。

[consumer.rs](consumer.rs)用Rust std::fs创建空文件、257 B及16385 B输入，运行已构建的Sharpest EXE，核对完整字节、截断、Unicode、缺失／目录／空路径／设备和同路径拒绝。产物及输入输出放入忽略的artifacts目录：

~~~powershell
New-Item -ItemType Directory -Force artifacts/file-stream-check | Out-Null
rustc --edition=2021 -C opt-level=1 examples/file-stream/consumer.rs -o artifacts/file-stream-check/consumer.exe
.\artifacts\file-stream-check\consumer.exe (Resolve-Path artifacts/file-stream.exe) (Resolve-Path artifacts/file-stream-check)
~~~

成功输出ok。这是有限功能核对，不是性能基准；Rust不是普通Sharpest构建的依赖。
