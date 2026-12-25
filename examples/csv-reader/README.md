# 可复用 UTF-16 CSV 缓冲区读取器

从仓库根目录执行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/csv-reader/Program.sp modules/TinyCsvParser/CsvMappingError.sp modules/TinyCsvParser/CsvFieldRange.sp modules/TinyCsvParser/CsvOptions.sp modules/TinyCsvParser/CsvTokenizer.sp modules/TinyCsvParser/CsvBufferReader.sp --profile release
```

示例包含带未闭合引号的注释、跳过表头、引号内换行、CRLF 与无终止换行的末条记录，成功退出码为 0。每条记录的文本和字段范围借用读取器；最后使用结束后才能 MoveNext/Reset。API 接管完整 char[] 输入并复用字段缓冲区，尚未提供流/编码与实体映射。契约见 [RFC 0052](../../docs/rfcs/0052-csv-buffer-reader.md)。
