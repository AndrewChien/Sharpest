# CSV 整行实体映射

这个示例组合实体工厂和三个字段setter，将Int32、bool及拥有UTF-16文本映射到Person。配置通过泛型静态分派复用；没有转换后的中间拥有文本，Name转换器直接复制最终字段视图。

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/csv-entity-mapping/Program.sp modules/TinyCsvParser/CsvEntityMapping.sp modules/TinyCsvParser/CsvFieldMapping.sp modules/TinyCsvParser/CsvFieldConverters.sp modules/TinyCsvParser/CsvRow.sp modules/TinyCsvParser/CsvOptions.sp modules/TinyCsvParser/CsvFieldRange.sp modules/TinyCsvParser/CsvBufferReader.sp modules/TinyCsvParser/CsvTokenizer.sp modules/TinyCsvParser/CsvMappingError.sp lib/Sharpest.Text/Utf16Parser.sp lib/Sharpest.Text/Utf16String.sp --profile release
```

输入三条记录，中间一条的Id无效。示例检查该错误的记录索引1、物理行号2、列号0，将另两条成功实体保存到List，在读取器Reset后验证Id／Active及独立Name内容；成功退出0。

`Map`成功转交实体，失败释放已构造实体并返回位置。低层`TryMap`失败也输出完整有效、可能已部分赋值的实体，由调用者管理；它不提供回滚。列号读取一次，字段按Append顺序执行，后续阶段在首个失败后跳过。语义及限制见[RFC 0073](../../docs/rfcs/0073-csv-entity-mapping.md)，Rust主对照见[验证入口](../../benchmarks/csv-entity-mapping/README.md)。完整上游反射配置和整个CSV包仍未迁移。
