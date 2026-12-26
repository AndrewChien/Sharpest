# 接口约束与 CSV 字段转换

借用具体转换器，经 `where TConverter : ICsvFieldConverter<TValue>` 调用泛型字段转换算法。输入保持只读借用，输出通过 out 初始化；转换器不需要动态接口值、装箱或运行时字典。

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- build examples/interface-constraints/Program.sp modules/TinyCsvParser/CsvFieldConverters.sp lib/Sharpest.Text/Utf16Parser.sp --profile release -o artifacts/interface-constraints.exe
& artifacts/interface-constraints.exe
```

成功返回0。当前实现和边界见 [RFC 0070](../../docs/rfcs/0070-static-interface-constraints.md)。这是原生字段 API，尚未恢复上游带反射属性／基类的完整 ITypeConverter API。
