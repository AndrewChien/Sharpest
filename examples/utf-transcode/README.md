# 显式 UTF-8／UTF-16 转码

```powershell
dotnet run --project src/Sharpest.Cli -c Release --no-build -- run examples/utf-transcode/Program.sp lib/Sharpest.Text/UtfTranscoder.sp lib/Sharpest.Text/Utf8.sp lib/Sharpest.Text/Utf16String.sp --profile release
```

本例把 UTF-8 借用输入转换成唯一拥有的 char[]，交给 Utf16String，随后重新编码为独立 byte[]，检查全部输出和失败清空。源码不增加语法；转换失败的偏移相对传入视图，严格拒绝无效输入，不替换码点。UTF-16 的未配对代理项仍可存于 Utf16String，但无法编码为严格 UTF-8。

接口、资源和超长输出边界见 [RFC 0086](../../docs/rfcs/0086-strict-utf-transcoding.md)。
