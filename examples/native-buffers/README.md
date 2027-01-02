# 原生批量缓冲区导入

Sharpest把ReadOnlySpan<int>／Span<int>展开为数据指针和有符号32位元素数量，一次调用Rust处理整个缓冲区。示例复制三个整数并加10，返回输入总和；输出依次为6、11、13，退出0。

先在仓库根目录显式构建示例Rust库。示例需要rustc；Sharpest不会自动运行Rust或Cargo。

~~~powershell
New-Item -ItemType Directory -Force examples/native-buffers/bin/release | Out-Null

rustc --edition=2021 --crate-type=cdylib -C opt-level=1 -C panic=abort examples/native-buffers/math.rs -o examples/native-buffers/bin/release/buffer_math.dll

dotnet run --project src/Sharpest.Cli -- check examples/native-buffers/NativeBuffers.spproj

dotnet run --project src/Sharpest.Cli -- run examples/native-buffers/NativeBuffers.spproj --profile release
~~~

Rust DLL和原生EXE部署在同一个release目录；过程产物留在忽略的bin目录。解释器可在当前PowerShell会话中通过临时搜索路径加载该DLL：

~~~powershell
$env:PATH = (Resolve-Path examples/native-buffers/bin/release).Path + [IO.Path]::PathSeparator + $env:PATH

dotnet run --project src/Sharpest.Cli -- interpret examples/native-buffers/NativeBuffers.spproj
~~~

CopyAdd的实际C ABI参数顺序为source指针、source数量、destination指针、destination数量、delta。长度以元素计，不能误写为字节数或Rust usize；这是Sharpest明确的视图ABI，不是CLR P/Invoke封送兼容保证。

原生程序直接传递已有缓冲区；解释器使用调用期间固定的临时数值数组，并在返回后写回可写视图。调用需要unsafe，外部代码只可同步访问给定范围，不得保存／返回／释放地址；空视图不得解引用，可写借用继续接受独占检查。完整契约见[RFC 0322](../../docs/rfcs/0322-native-buffer-imports.md)，基础导入和标量引用见[RFC 0320](../../docs/rfcs/0320-native-scalar-imports.md)与[RFC 0321](../../docs/rfcs/0321-native-scalar-borrows.md)。
