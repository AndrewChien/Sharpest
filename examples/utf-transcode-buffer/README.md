# 复用调用者缓冲区进行严格 UTF 转码

从仓库根目录执行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release --no-build -- run examples/utf-transcode-buffer/Program.sp lib/Sharpest.Text/UtfTranscoder.sp lib/Sharpest.Text/Utf8.sp --profile release
```

成功退出码为 0。程序重复使用同一组栈缓冲区，核对完整 UTF-8／UTF-16 内容、NUL／BOM、切片哨兵，以及容量不足和非法输入时目标保持原值。

`TryDecodeUtf8Into`／`TryEncodeUtf8Into` 借用目标 Span，不申请转换输出数组。成功时 written 是实际写入数，errorOffset 为 -1；容量不足时 false／0／-1；非法输入时 false／0／原始输入偏移，即使目标容量为零也会先完成验证。所有失败保持目标原样。它们是显式 Sharpest 源码库接口，不是 System.Text.Encoding 的完整兼容实现。

契约见 [RFC 0087](../../docs/rfcs/0087-caller-buffer-utf-transcoding.md)。返回独立拥有数组的接口继续见 [原转码示例](../utf-transcode/README.md)。零函数内堆请求需要与调用者缓冲区的存储成本分开，运行速度按 Rust 主对照另行验收。
