# CSV 类型化列映射

从同一个 CsvRow 中读取 Int32、带引号的 Int32 和 bool 列；非负缺列作为空字段传入可空转换器，得到成功的 null。配置使用单 get 自动属性，泛型接口读取列号后直接调用转换器。

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/csv-field-mapping/Program.sp modules/TinyCsvParser/CsvFieldMapping.sp modules/TinyCsvParser/CsvFieldConverters.sp modules/TinyCsvParser/CsvRow.sp modules/TinyCsvParser/CsvOptions.sp modules/TinyCsvParser/CsvFieldRange.sp lib/Sharpest.Text/Utf16Parser.sp lib/Sharpest.Text/Utf16String.sp --profile release
```

正确执行以0退出。scratch 由调用者提供；行、范围和 scratch 按既有来源规则借用。负列号和容量不足会 panic。本例没有实体自动构造、反射配置、表头匹配或完整上游 API；契约与后续边界见 [RFC 0072](../../docs/rfcs/0072-interface-getters-field-mapping.md)。
