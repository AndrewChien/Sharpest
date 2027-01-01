# 数值多结果输出

`Api.sp` 将已有数值 API 导出为 Windows x64 C ABI：Divide 使用 long 返回商并以 out long 返回余数；Bounds 从 double 视图计算 min／max，以两个 out double 返回，状态为 int。空范围返回 0，两个输出均为 NaN；非空返回 1，Min／Max 沿现有浮点语义处理 NaN 与符号零。

在仓库根目录执行：

~~~powershell
dotnet run --project src/Sharpest.Cli -- build-library examples/numeric-outputs/Api.sp --export divide=Sharpest.Numerics.Native.Api.Divide --export bounds=Sharpest.Numerics.Native.Api.Bounds --profile release -o artifacts/numeric-outputs.dll

dotnet restore examples/numeric-outputs/host/Host.csproj --locked-mode
dotnet run --project examples/numeric-outputs/host -c Release --no-restore -- artifacts/numeric-outputs.dll
~~~

固定 .NET 10.0.10 的宿主验证商和余数都超出 32 位范围的计算、double 输入保持、两个浮点输出和空输入。输入数组固定至同步返回，输出直接使用 out long／out double。C／C++ 声明见 [numeric.h](numeric.h)，链接使用构建生成的 `.lib`，运行时提供相应 DLL。

每个 out 指针须非空并满足其数值类型的目标对齐，long／double 当前均为 8 B；宿主保证完整对应字节数的可写区域。包装器不读取旧值，函数内使用独立槽，正常返回后按参数顺序复制。输出允许同址、部分重叠或覆盖可写的输入存储；重叠字节按复制次序覆盖，不赋予原子提交或通用失败回滚。

零除和最小 long 除以 -1 沿既有 panic 70。输出协议、十三种数值类型、未开放边界与宿主责任见 [RFC 0252](../../docs/rfcs/0252-numeric-copyout-exports.md)，缓冲区见 [RFC 0251](../../docs/rfcs/0251-numeric-buffer-exports.md)。本例用于接口正确性，不是性能或内存基准。
