# 使用BinaryPrimitives处理协议字节

Api.sp使用标准System.Buffers.Binary.BinaryPrimitives声明，展示大小端整数读取、double原始位模式读写、Try失败及字节反转。输入为ReadOnlySpan<byte>，输出为Span<byte>，可以直接处理数组窗口或栈缓冲区。示例在偏移1处读写，不要求标量对齐；写入保留窗口外的哨兵字节。

在仓库根执行，需可用的Windows x64链接工具和rustc：

~~~powershell
dotnet run --project src/Sharpest.Cli -- check examples/binary-primitives/BinaryPrimitives.spproj

dotnet run --project src/Sharpest.Cli -- build-library examples/binary-primitives/BinaryPrimitives.spproj --profile release -o artifacts/binary-primitives/binary.dll

rustc --edition=2021 -C opt-level=2 -C panic=abort -L native=artifacts/binary-primitives examples/binary-primitives/consumer.rs -o artifacts/binary-primitives/consumer.exe

artifacts/binary-primitives/consumer.exe
~~~

消费者预期输出ok并退出0，以Rust原生字节转换核对结果。DLL、导入库及消费者放在同一忽略的artifacts目录。普通Sharpest构建不要求Rust；测试直接复用Api.sp和consumer.rs，再附加所有受支持标量的输入，实际执行批次见[进度](../../docs/进度.md)。

普通Read／Write在短缓冲区上触发现有边界失败，原生退出70；TryRead返回false且out为默认值，TryWrite返回false且不改目标。浮点保留NaN载荷及负零。操作不创建拥有数组或进行结构封送。完整类型和迁移边界见[RFC 0328](../../docs/rfcs/0328-binary-primitives.md)，本例用于功能验证，不是性能基准。
