# CSV 字段值与反转义

读取引号转义字段 `"a""b"` 和普通字段，复用同一个三字符 scratch，再推进下一条记录。

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/csv-fields/Program.sp modules/TinyCsvParser/CsvMappingError.sp modules/TinyCsvParser/CsvFieldRange.sp modules/TinyCsvParser/CsvOptions.sp modules/TinyCsvParser/CsvTokenizer.sp modules/TinyCsvParser/CsvBufferReader.sp --profile release
```

`CurrentFieldCount()` 返回当前有效字段数，`CurrentFieldLength(index)` 返回反转义后的 UTF-16 码元数。`CurrentField(index,scratch)` 对普通字段返回输入切片，对需要反转义的字段使用 scratch 的有效前缀；scratch 容量不足 panic 70。调用者可以先查精确长度再分配，或为整个读取过程预留可复用缓冲区。

视图只读，并保守借用读取器和 scratch；最后使用后才能复用缓冲区、MoveNext 或 Reset。完整契约与上游标志的细节见 [RFC 0053](../../docs/rfcs/0053-csv-field-values.md)。这仍是显式 UTF-16 缓冲区 API，原始 ref struct、GetString、泛型映射和 Stream/Encoding 接口尚未实现。
