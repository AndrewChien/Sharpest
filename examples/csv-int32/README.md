# CSV UTF-16 整数字段

从仓库根目录执行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/csv-int32/Program.sp lib/Sharpest.Text/Utf16Parser.sp modules/TinyCsvParser/CsvMappingError.sp modules/TinyCsvParser/CsvFieldRange.sp modules/TinyCsvParser/CsvOptions.sp modules/TinyCsvParser/CsvTokenizer.sp modules/TinyCsvParser/CsvBufferReader.sp --profile release
```

成功退出码为 0。示例直接解析 CurrentField 的 UTF-16 视图，覆盖跳过表头、正负 Int32 边界、带引号的空白、反转义后非法字段、尾部 NUL、scratch 复用及 Reset。失败输出为零，解析不创建临时拥有文本，也不要求转为 UTF-8。

接口对齐固定 TinyCsvParser 默认 Int32Converter 的 InvariantCulture/NumberStyles.Integer 行为，见 [RFC 0057](../../docs/rfcs/0057-utf16-int32-parsing.md)。完整泛型实体映射、可配置格式/区域、流和编码仍待实现。
