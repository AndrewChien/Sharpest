# Sharpest 源码库

这里的 `.sp` 文件由 Sharpest 自身编译。当前通过显式多文件输入使用；包解析、自动导入和二进制包格式仍待实现。

`Sharpest.Text/Utf8.sp` 提供严格 UTF-8 验证、标量计数与逐个解码，输入为借用的 `ReadOnlySpan<byte>`，调用不取得缓冲区所有权，也不建立永久有效性状态。详细契约见 `docs/rfcs/0030-utf8-validation.md`。

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- build examples/utf8/Program.sp lib/Sharpest.Text/Utf8.sp --profile release -o artifacts/utf8.exe
artifacts/utf8.exe
```

库内源码保留现有 C# 表面语法，可以作为 C# 显式编译输入运行行为对照；文件扩展名仍统一为 `.sp`。

内建 UTF-8 `string` 的 FromUtf8 自动使用本库验证器的编译器嵌入副本；应用不需要额外传入此文件。字符计数与内容比较的可信源码在 `src/Sharpest.Compiler/Runtime/Text.sp`，仍使用 .sp 后缀。内建能力嵌入与显式源码库输入并存，尚未提供通用自动包导入。见 RFC 0031。

`Sharpest.Text/Utf8Parser.sp` 提供 `Utf8Parser.TryParseInt32(ReadOnlySpan<byte>, out int)`：整段 ASCII 十进制、可选正负号、严格 Int32 范围，失败时输出零。它只借用输入，不增加堆分配；空白、NUL、非 ASCII 数字、格式后缀和溢出均拒绝。文法、计算安全与借用契约见 [RFC 0040](../docs/rfcs/0040-utf8-int32-parsing.md)。

```powershell
dotnet run --project src/Sharpest.Cli -c Release --no-build -- build examples/utf8-int32/Program.sp lib/Sharpest.Text/Utf8Parser.sp --profile release -o artifacts/utf8-int32.exe
& .\artifacts\utf8-int32.exe
```
