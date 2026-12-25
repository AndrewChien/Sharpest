# TinyCsvParser 字段切分探针

这个示例用于检验实际 C# 状态机对 Sharpest 的需求。运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/csv-state-machine/Program.sp examples/csv-state-machine/SplitLine.sp --profile release
```

`Program.sp` 检查普通字段、引号内分隔符和双引号转义。退出码 0 表示这些检查通过。

`SplitLine.sp` 派生自 TinyCsvParser 提交 `1dd89c087df09f0547e449e3d10c5f563d33ee3e` 的 `CsvParser.cs` 中 `SplitLine` 和 `IsEscapeSequence`，保留原始循环、状态迁移、范围写入顺序及溢出路径。原始源码和 MIT 许可证位于 [third_party/tinycsvparser](../../third_party/tinycsvparser/upstream.json)。保留原作者版权；本目录适用该上游代码的 MIT 授权。

这是经过明确适配的叶函数，尚不是整个库的迁移版本：

| 原始接口/写法 | 本探针 |
| --- | --- |
| 私有实例函数及 `_options` | static 函数，显式传入 `in CsvOptions` |
| `ParseState` 枚举 | 保留原始 private 枚举声明、状态名与标签 |
| readonly record struct、位置构造 | 保留原始只读记录声明与三处位置构造 |
| `CsvMappingError?` 和插值消息 | `out CsvParseError? error`，含 RecordIndex/LineNumber/ColumnIndex/Code/Position；FormatError 按需恢复原始两条消息，拥有错误记录仍为适配 |
| 完整 `CsvOptions` | 仅分隔符、引号和转义字符三个字段 |

`error == null` 表示无错误；非空错误的 Code 为 1 表示字段内部出现未包围整个字段的引号，2 表示结束引号后出现非分隔符。RecordIndex/LineNumber 来自显式入参，ColumnIndex 为错误发生时已写字段数。错误位置沿用原函数消息中的 1 起始码元位置。`overflow` 和返回的已写字段数保留原含义；字段范围包含原始引号，解转义工作不在本函数内。

原始叶函数并不自行拒绝行尾未闭合引号；完整上游读取器另有处理。探针保留这一行为，不能用作完整 RFC 4180 解析器。泛型实体映射、跨行记录、注释、编码、流、异步、拥有错误记录及其 ToString 和公开 API 尚未迁移；保留的上游测试尚未作为整个包的测试运行。

FormatError 接收原始输入与错误元数据，生成上游原文；成功路径和只读取元数据的路径不分配消息。消息比较采用严格 UTF-8：若错误字符是孤立 UTF-16 代理项，元数据仍保留，格式化明确 panic 70，不使用替换字符冒充相同文本。

回归测试直接提取固定原始函数，配合原始 C# 模型执行，并逐项对照所有字段、标志、错误、未写槽及前后哨兵；原生开发态和发布态执行相同语料。语言契约见 [RFC 0045](../../docs/rfcs/0045-scalar-switch-statements.md)、[RFC 0046](../../docs/rfcs/0046-open-domain-enums.md)、[RFC 0047](../../docs/rfcs/0047-readonly-positional-records.md) 、[RFC 0048](../../docs/rfcs/0048-nullable-values.md) 与 [RFC 0049](../../docs/rfcs/0049-string-interpolation.md)。
