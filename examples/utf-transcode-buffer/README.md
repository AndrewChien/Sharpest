# 复用调用者缓冲区进行严格 UTF 转码

从仓库根目录执行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release --no-build -- run examples/utf-transcode-buffer/Program.sp lib/Sharpest.Text/UtfTranscoder.sp lib/Sharpest.Text/Utf8.sp --profile release
```

成功退出码为 0。程序重复使用同一组栈缓冲区，核对完整 UTF-8／UTF-16 内容、NUL／BOM、切片哨兵，以及容量不足和非法输入时目标保持原值。

`TryDecodeUtf8Into`／`TryEncodeUtf8Into` 借用目标 Span，不申请转换输出数组。成功时 written 是实际写入数，errorOffset 为 -1；容量不足时 false／0／-1；非法输入时 false／0／原始输入偏移，即使目标容量为零也会先完成验证。所有失败保持目标原样。它们是显式 Sharpest 源码库接口，不是 System.Text.Encoding 的完整兼容实现。

契约见 [RFC 0087](../../docs/rfcs/0087-caller-buffer-utf-transcoding.md)。返回独立拥有数组的接口继续见 [原转码示例](../utf-transcode/README.md)。零函数内堆请求需要与调用者缓冲区的存储成本分开，运行速度按 Rust 主对照另行验收。

## 从外部宿主提供输出缓冲区

`Api.sp` 导出 decode／encode，一次调用获得成功标志、written 和 errorOffset，直接写入宿主提供的已初始化存储。对应签名为：

```c
int32_t decode(const uint8_t *source, int32_t bytes,
    uint16_t *destination, int32_t capacity,
    int32_t *written, int32_t *error_offset);
int32_t encode(const uint16_t *source, int32_t code_units,
    uint8_t *destination, int32_t capacity,
    int32_t *written, int32_t *error_offset);
```

从仓库根目录执行：

```powershell
dotnet src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll build-library examples/utf-transcode-buffer/Api.sp lib/Sharpest.Text/UtfTranscoder.sp lib/Sharpest.Text/Utf8.sp --export decode=Sharpest.Text.Native.Api.Decode --export encode=Sharpest.Text.Native.Api.Encode --profile release -o artifacts/utf-transcode-buffer.dll
dotnet restore examples/utf-transcode-buffer/host/Host.csproj --locked-mode
dotnet run --project examples/utf-transcode-buffer/host -c Release --no-restore -- artifacts/utf-transcode-buffer.dll
```

宿主固定输入／输出数组到同步调用返回，检查往返、余部哨兵、非法输入和容量不足保持目标，成功以 0 退出并输出 JSON。宿主固定运行时 .NET 10.0.10；其数组、固定句柄与 CLR 成本不属于 Sharpest DLL 本身。此调用路径纳入 `eng/verify.ps1`。

非空可写视图必须与其他视图的字节范围不重叠；byte／char 类型不同仍检查重叠。相邻区域可以共用一个分配；空视图不占区域。全部形状、范围回绕和重叠检查先于函数体，违规 panic 70。out int 正常返回后按顺序复制，外部地址仍可同址或覆盖视图；这可能覆盖转码结果，常规宿主应使用独立输出变量。完整契约见 [RFC 0088](../../docs/rfcs/0088-writable-buffer-exports.md)，Rust 四库完整状态验证见[对照说明](../../benchmarks/writable-exports/README.md)。
