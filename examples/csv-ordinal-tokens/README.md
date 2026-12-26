# 配置 Ordinal 布尔 token

使用借用的 `Yes`／`No` UTF-16 配置，读取 CSV 字段并调用 `TryConvert` 或 `TryConvertNullable`。示例包含配置复制／转发、表头、引号字段、空白 nullable、区分大小写失败、scratch 复用、reader 推进／Reset，以及配置最后使用后修改 token 拥有者。

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/csv-ordinal-tokens/Program.sp lib/Sharpest.Text/Utf16Parser.sp modules/TinyCsvParser/OrdinalBoolConverter.sp modules/TinyCsvParser/CsvMappingError.sp modules/TinyCsvParser/CsvFieldRange.sp modules/TinyCsvParser/CsvOptions.sp modules/TinyCsvParser/CsvTokenizer.sp modules/TinyCsvParser/CsvBufferReader.sp --profile release
```

成功退出码为0。空输入／全 Unicode 空白先按上游基类处理：非可空失败，可空成功 null；即使配置 token 本身是空白，亦不覆盖这一步。非空白 token 完全按 UTF-16 码元比较，真假相同则真优先。转换器借用 token 的存储，调用者必须保证它在最后一次使用前有效，不能修改或转交。

接口及迁移差异见 [RFC 0066](../../docs/rfcs/0066-ordinal-bool-tokens.md)。完整比较模式、原始泛型转换器和完整模块仍待实现。
