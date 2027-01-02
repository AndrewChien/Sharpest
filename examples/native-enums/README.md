# 原生枚举 ABI

WireState保留ushort底层表示，Rust边界使用u16。示例先取得已命名的Done，再取得未命名值60000；输出依次为2、60000，退出0。没有枚举对象、字符串转换或成员有效性过滤。

先在仓库根目录显式构建示例Rust库。示例需要rustc；Sharpest不会自动执行Rust或Cargo。

~~~powershell
New-Item -ItemType Directory -Force examples/native-enums/bin/release | Out-Null

rustc --edition=2021 --crate-type=cdylib -C opt-level=1 -C panic=abort examples/native-enums/math.rs -o examples/native-enums/bin/release/enum_math.dll

dotnet run --project src/Sharpest.Cli -- check examples/native-enums/NativeEnums.spproj

dotnet run --project src/Sharpest.Cli -- run examples/native-enums/NativeEnums.spproj --profile release
~~~

Rust DLL和原生EXE部署在同一个release目录；过程产物留在忽略的bin目录。解释器可在当前PowerShell会话中通过临时搜索路径加载该DLL：

~~~powershell
$env:PATH = (Resolve-Path examples/native-enums/bin/release).Path + [IO.Path]::PathSeparator + $env:PATH

dotnet run --project src/Sharpest.Cli -- interpret examples/native-enums/NativeEnums.spproj
~~~

八种既有整数底层枚举均可用于导入／导出的按值参数、返回值、数值输出及Span缓冲区。导入支持in/ref/out；导出out沿原有复制输出协议，in/ref同步直接借用见[RFC 0324](../../docs/rfcs/0324-native-reference-exports.md)。底层相同的不同枚举仍有独立语言类型，不能隐式互换。

调用需要unsafe；外部代码须使用对应固定宽度整数。Sharpest允许所有底层位模式，不应把外部边界直接声明为只有少数合法判别值的Rust枚举。完整表示、缓冲区与借用契约见[RFC 0323](../../docs/rfcs/0323-native-enum-abi.md)。
