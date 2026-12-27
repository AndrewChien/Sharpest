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

`Sharpest.Text/Int32Records.sp` 组合上述两个库，提供 `Int32Records.TrySum(ReadOnlySpan<byte>, out int sum, out int count, out int errorOffset)`：逐行解析非空 UTF-8 标签、TAB 和 Int32，接受 LF/CRLF；验证各条及累计和范围，失败不返回部分汇总。显式编译时同时传入 Utf8.sp、Utf8Parser.sp 和本文件。库不复制、不接管输入，也不增加解析分配；语义及实际 .NET 文件宿主见 [RFC 0041](../docs/rfcs/0041-readonly-buffer-exports.md)和[记录模块示例](../examples/int32-records/README.md)。

`Sharpest.Text/Utf16Parser.sp` 提供 `Utf16Parser.TryParseInt32(ReadOnlySpan<char>, out int)`，直接解析完整 UTF-16 字段，对齐固定 TinyCsvParser 默认转换器的 InvariantCulture/NumberStyles.Integer 行为，包含前后 ASCII 整数空白和尾部 NUL。失败输出为零，无转码或解析分配；区别于 Utf8Parser 的严格文法。契约见 [RFC 0057](../docs/rfcs/0057-utf16-int32-parsing.md)，用法见 [CSV 整数字段示例](../examples/csv-int32/README.md)。

`Sharpest.Text/Utf16String.sp` 提供唯一拥有、不可变的完整 UTF-16 码元文本：Length、整数索引、只读 AsSpan、显式 Clone，以及 FromArray/IntoArray 的数组所有权转交。FromChars 显式复制，空值使用 Empty；未配对代理项保持原值。显式多文件用法见 [UTF-16 示例](../examples/utf16-string/README.md)，所有权、默认值和迁移边界见 [RFC 0055](../docs/rfcs/0055-utf16-owned-text.md)。

`Utf16Parser.TryParseBoolean`、`TryParseNullableBoolean`、`TryParseNullableInt32` 对齐固定 CSV 默认 bool／bool?／int? 转换：布尔为不修剪的大小写不敏感 true／false，可空空字段或全 Unicode 空白成功得到 null；无效输入清除旧输出。均直接借用 UTF-16，无转码或解析分配。它们是显式源码库接口，原始泛型转换器和自定义配置继续实现，见 [RFC 0065](../docs/rfcs/0065-default-csv-conversions.md)和[字段转换示例](../examples/csv-conversions/README.md)。

`Utf16Parser.TryParseBooleanOrdinal`／`TryParseNullableBooleanOrdinal` 接收调用者提供的两个 ReadOnlySpan<char> token，按完整 UTF-16 Ordinal 比较，保留原始 CSV 基类对空／全空白输入的优先处理、真值优先和失败清空。配置复用可使用 [OrdinalBoolConverter 模块](../modules/TinyCsvParser/OrdinalBoolConverter.sp)，它只借用 token，不分配或复制配置。契约见 [RFC 0066](../docs/rfcs/0066-ordinal-bool-tokens.md)。

视图的 int/byte/char/bool 元素可使用 `SequenceEqual` 作完整值相等判断；Ordinal token 转换复用该原语，两侧均只读借用，不新增拥有存储。类型、求值和别名限制见 [RFC 0067](../docs/rfcs/0067-scalar-sequence-equal.md)和[示例](../examples/sequence-equal/README.md)。

`Sharpest.Text/UtfTranscoder.sp` 提供严格 `TryDecodeUtf8(ReadOnlySpan<byte>,out char[],out int)`／`TryEncodeUtf8(ReadOnlySpan<char>,out byte[],out int)`。借用输入、返回独立拥有数组；非法输入失败清空输出，偏移相对原视图。非空成功一次精确输出分配，空／非法输出不分配；BOM、NUL和非字符保持，UTF-16孤立代理项拒绝。显式编译同时传入 Utf8.sp，见 [RFC 0086](../docs/rfcs/0086-strict-utf-transcoding.md)和[示例](../examples/utf-transcode/README.md)。


`UtfTranscoder.TryDecodeUtf8Into`／`TryEncodeUtf8Into` 接收调用者Span输出，不申请转换输出数组。先严格验证再检查容量，失败written=0且整段目标保持；非法输入返回原始偏移，容量不足errorOffset=-1。成功只写有效前缀，余部保持，允许复用数组、集合有效前缀或栈缓冲区。详见 [RFC 0087](../docs/rfcs/0087-caller-buffer-utf-transcoding.md)和[示例](../examples/utf-transcode-buffer/README.md)。
