# 默认 bool、bool? 与 int? 字段转换

本示例读取分号 CSV，跳过表头，直接将 `reader.CurrentField(index,scratch)` 交给 UTF-16 转换函数。覆盖混合大小写布尔、空字段／Unicode 空白得到 null、Int32 最小值、需要反转义的无效布尔、尾部 NUL 整数和 Reset；失败时检查旧输出已清除。

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/csv-conversions/Program.sp lib/Sharpest.Text/Utf16Parser.sp modules/TinyCsvParser/CsvMappingError.sp modules/TinyCsvParser/CsvFieldRange.sp modules/TinyCsvParser/CsvOptions.sp modules/TinyCsvParser/CsvTokenizer.sp modules/TinyCsvParser/CsvBufferReader.sp --profile release
```

成功以退出码 0 结束。调用只借用字段，scratch 可以在最后使用后重新写入，读取器可以推进或 Reset，不需要为类型转换创建临时拥有文本。缓冲区和 scratch 仍由调用者分配并正常释放。

默认 BoolConverter 不修剪空白，`" true "` 属于无效布尔；可空入口只把空输入或全 Unicode 空白当成成功的 null。完整契约见 [RFC 0065](../../docs/rfcs/0065-default-csv-conversions.md)。这些入口对齐固定默认转换行为，原始泛型转换器类和映射 API 尚未迁移。
