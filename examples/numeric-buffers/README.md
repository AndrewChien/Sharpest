# 浮点与宽整数缓冲区导出

当前 Windows x64 C ABI 支持十三种数值类型的 `Span<T>`／`ReadOnlySpan<T>`。本例使用 float 输入与 double 输出，执行 `destination[i] = source[i] * gain + offset`，返回 double 总和并通过 out int 写入数量。参数与元素传输保持各自精度，不构造中转数组。

在仓库根目录执行：

~~~powershell
dotnet run --project src/Sharpest.Cli -- build-library examples/numeric-buffers/Api.sp --export scale=Sharpest.Numerics.Native.Api.Scale --profile release -o artifacts/numeric-buffers.dll

dotnet restore examples/numeric-buffers/host/Host.csproj --locked-mode
dotnet run --project examples/numeric-buffers/host -c Release --no-restore -- artifacts/numeric-buffers.dll
~~~

固定 .NET 10.0.10 的宿主将两个数组固定至同步调用返回，核对完整输出、未使用尾部、输入保持、容量失败与 null 零长度输入。成功时输出 `sum=6.5` 及三个结果。C／C++ 声明见 [numeric.h](numeric.h)，链接使用构建生成的 `.lib`，运行时提供相应 DLL。

视图在边界展开为指针及有符号 32 位**元素数量**。float 输入指针要求 4 B 对齐，double 输出要求 8 B 对齐；非空指针即使零长度也需对齐。宿主提供完整、已初始化且稳定的有效区域；非空输入与可写目标的字节范围不重叠。out int 正常返回后复制，可覆盖视图或与其他 out 同址。

容量不足时本算法先返回 NaN、written=0 并保持目标。这是示例函数的明确行为，普通导出函数失败不自动回滚。非法描述符在函数体前以 panic 70 终止。全部数值映射、对齐与范围规则见 [RFC 0251](../../docs/rfcs/0251-numeric-buffer-exports.md)，标量导出见 [RFC 0250](../../docs/rfcs/0250-numeric-scalar-exports.md)。本例用于调用正确性，不是性能或内存基准。
