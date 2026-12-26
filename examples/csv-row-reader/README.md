# 从 CSV 读取器构造行并保存字段

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/csv-row-reader/Program.sp lib/Sharpest.Text/Utf16String.sp modules/TinyCsvParser/CsvRow.sp modules/TinyCsvParser/CsvBufferReader.sp modules/TinyCsvParser/CsvTokenizer.sp modules/TinyCsvParser/CsvOptions.sp modules/TinyCsvParser/CsvFieldRange.sp modules/TinyCsvParser/CsvMappingError.sp --profile release
```

程序以 0 退出。它以相同 options 构造读取器，从 CurrentText/CurrentRanges 与位置元数据构造 CsvRow；在循环中读取 scratch 视图、保存独立 Utf16String，随后推进至 EOF、Reset，再核对所有保存字段。初始字段容量为一，实际两列会扩容；引号字段包含一次转义。

行及其借用结果最后使用后才允许 MoveNext、Reset 或写入原始存储。GetString 的返回值独立拥有 UTF-16 数据，可放入 List 跨记录保存；普通赋值与值传参仍遵守移动规则。源文件依赖显式列出，既有 CsvBufferReader 的最小依赖没有扩大。完整接口与迁移差异见 [RFC 0061](../../docs/rfcs/0061-csv-row-owned-text.md)。
