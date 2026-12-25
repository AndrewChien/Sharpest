# TinyCsvParser 原生缓冲区读取与字段切分

这是固定 TinyCsvParser 提交 `1dd89c087df09f0547e449e3d10c5f563d33ee3e` 的部分迁移。它提供同步 UTF-16 缓冲区逻辑记录读取、单行字段范围切分与原始拥有错误记录；整个包、泛型映射、编码/流和异步尚未迁移。

`CsvFieldRange.sp`、`CsvMappingError.sp` 直接复制自 [固定原始模型](../../third_party/tinycsvparser/upstream.json)，保持源码字节与命名空间，仅将后缀改为 `.sp`。保留上游 MIT 版权声明，授权见 [LICENSE](../../third_party/tinycsvparser/LICENSE)。

`CsvTokenizer.sp` 派生自原始 SplitLine/IsEscapeSequence，保留状态迁移、范围写入、两条错误消息和提前返回。适配为 public static 入口、显式 `in CsvOptions`，原来的 `_options` 改为该实参；CsvOptions 已移回原始 Models 命名空间，恢复只读位置记录、Delimiter/QuoteChar/EscapeChar/SkipHeader/CommentCharacter 五字段、可选参数及 Default/Rfc4180 静态预设；仅明确删除尚无原生实现的 Encoding 字段、using 和对应实参。SkipHeader/CommentCharacter 由外层读取器解释，原始 SplitLine 不使用它们。完整 Encoding/流处理仍未支持。

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/csv-owned-errors/Program.sp modules/TinyCsvParser/CsvMappingError.sp modules/TinyCsvParser/CsvFieldRange.sp modules/TinyCsvParser/CsvOptions.sp modules/TinyCsvParser/CsvTokenizer.sp --profile release
```

入口为 `TinyCsvParser.Native.CsvTokenizer.SplitLine`，范围和错误类型位于原始 `TinyCsvParser.Models` 命名空间。错误为 null 表示无错；非空时可显式转换为 CsvMappingError，移动其拥有值，再借用 Value 或显式调用 ToString。普通属性读取不会隐式克隆错误文本。

此入口在错误发生时生成原始消息；成功路径不生成消息。需要先取得错误位置、以后再格式化的调用者，可使用独立的 [元数据探针](../../examples/csv-state-machine/README.md)。错误字符是孤立 UTF-16 代理项时，上游 .NET string 可以保留它，本入口的 UTF-8 消息构造明确 panic 70；元数据路径仍可保留该码元。原始叶函数并不自行拒绝行尾未闭合引号，完整上游读取器另有处理。

记录的移动、借用、默认字符串差异与限制见 [RFC 0050](../../docs/rfcs/0050-owning-records.md)，静态 getter 与位置默认参数见 [RFC 0051](../../docs/rfcs/0051-static-getters-record-defaults.md)。这不是完整 RFC 4180 解析器，也不代表第二个完整真实模块已经验收。

## 可复用缓冲区读取器

[CsvBufferReader.sp](CsvBufferReader.sp) 接管完整 char[] 输入和显式初始字段容量，支持 CR/LF/CRLF、引号内原始换行、注释、跳过表头、末条记录、错误记录、范围缓冲区扩容与 Reset。CurrentText/CurrentRanges 返回借用视图，最后使用结束后才能前进或重置；文本直接切片输入，无逐行复制。注释保留索引 -1，数据与错误分别按原始规则维护记录索引和物理行号。字段内容仍以范围/标志表示，尚未反转义或做实体映射。

[完整运行示例](../../examples/csv-reader/README.md)与 [RFC 0052](../../docs/rfcs/0052-csv-buffer-reader.md)说明接口、寿命和 EOF 状态。该缓冲区 API 明确区别于上游完整 Stream/Encoding/泛型 API；完整包与 E08 继续进行。
