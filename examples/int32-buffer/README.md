# Int32 调用者缓冲区

`Api.sp` 导出同步整数批处理：`destination[i]=source[i]*33+seed+i`，所有 int 运算按模 2^32 回绕。一次调用返回完整目标、written 和 checksum；容量不足时返回 0、written=0、checksum=seed，保持目标元素。成功返回 1，未使用目标尾部保持原值。

在仓库根目录执行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- build examples/int32-buffer/Program.sp examples/int32-buffer/Api.sp --profile release -o artifacts/int32-buffer.exe
./artifacts/int32-buffer.exe
dotnet run --project src/Sharpest.Cli -c Release -- build-library examples/int32-buffer/Api.sp --export transform=Sharpest.Numerics.Native.Api.Transform --profile release -o artifacts/int32-buffer.dll
dotnet restore examples/int32-buffer/host/Host.csproj --locked-mode
dotnet run --project examples/int32-buffer/host -c Release --no-restore -- artifacts/int32-buffer.dll
```

最后一个命令使用固定 .NET 10.0.10 宿主，覆盖空输入、整数极值、容量不足、完整输出、输入保持与目标两端哨兵。宿主固定数组至同步返回；指针不会使数组自动固定或建立 GC 根。

C 边界签名：

```c
int32_t transform(const int32_t *source, int32_t length,
    int32_t *destination, int32_t capacity, int32_t seed,
    int32_t *written, int32_t *checksum);
```

长度／容量按 int 元素数量计，整数视图要求 4 B 对齐，非空输入与目标不重叠；宿主提供完整有效、已初始化且稳定的存储。null 零长度合法，非 null 零长度仍需对齐。out 使用独立槽并在正常返回后顺序复制，允许 out 彼此同址或覆盖视图；这种覆盖也会发生在容量失败返回之后。非法描述符以 panic 70 终止。完整契约见 [RFC 0103](../../docs/rfcs/0103-int32-buffer-exports.md)。

Rust 主对照与资源／代码检查见 [整数缓冲区验证](../../benchmarks/int32-buffer/README.md)。此示例本身不构成吞吐、内存或 GC 补充胜出的证明。
