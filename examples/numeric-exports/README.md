# 数值标量导出

`Api.sp` 将 64 位有符号计算、float／double 混合运算、64 位无符号结果与 UTF-16 码元作为 Windows x64 C ABI 导出。宿主通过普通 .NET 委托调用原生 DLL。

在仓库根目录执行：

~~~powershell
dotnet run --project src/Sharpest.Cli -- build-library examples/numeric-exports/Api.sp --export scale=Sharpest.Numerics.Native.Api.Scale --export combine=Sharpest.Numerics.Native.Api.Combine --export echo_code_unit=Sharpest.Numerics.Native.Api.EchoCodeUnit --profile release -o artifacts/numeric-exports.dll

dotnet restore examples/numeric-exports/host/Host.csproj --locked-mode
dotnet run --project examples/numeric-exports/host -c Release --no-restore -- artifacts/numeric-exports.dll
~~~

宿主固定使用 .NET 10.0.10，检查一个超出 32 位范围的负整数输入、混合浮点参数、无符号高位及未配对代理码元。成功时输出计算结果并退出 0。C／C++ 声明见 [numeric.h](numeric.h)，链接时使用构建生成的 `.lib`，运行时提供相应 DLL。

Sharpest `char` 在此传递一个 `uint16_t` 码元，.NET 委托也显式使用 `ushort`，避免默认字符封送改变数据。它不解码 Unicode、不验证代理项，也不是 C 的窄 `char` 或 Rust `char`。

全部支持类型、视图混合调用、引用参数边界与浮点环境要求见 [RFC 0250](../../docs/rfcs/0250-numeric-scalar-exports.md)。本示例用于互操作正确性，不是性能或内存基准。
