# UTF-16 拥有文本与跨记录字段

示例保存带孤立代理项及转义引号的字段，推进并 Reset 读取器，再检查保存值；随后 Clone 并把原值消费为 char[]，确认修改数组不会改变副本。

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/utf16-string/Program.sp lib/Sharpest.Text/Utf16String.sp modules/TinyCsvParser/CsvMappingError.sp modules/TinyCsvParser/CsvFieldRange.sp modules/TinyCsvParser/CsvOptions.sp modules/TinyCsvParser/CsvTokenizer.sp modules/TinyCsvParser/CsvBufferReader.sp modules/TinyCsvParser/CsvFieldValues.sp --profile release
```

`Utf16String.Length` 和 `text[index]` 保留 C# UTF-16 码元习惯；FromArray/IntoArray 转交唯一存储，FromChars/Clone 显式复制。AsSpan 返回只读借用视图，跨记录保存使用 `CsvFieldValues.ReadOwned(in reader,index)` 取得独立拥有值。完整契约见 [RFC 0054](../../docs/rfcs/0054-instance-getters-indexers.md) 与 [RFC 0055](../../docs/rfcs/0055-utf16-owned-text.md)。原始 ref struct、GetString 和完整 System.String/流/映射 API 仍待实现。
