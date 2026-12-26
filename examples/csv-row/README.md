# CSV 行视图与拥有文本

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/csv-row/Program.sp lib/Sharpest.Text/Utf16String.sp modules/TinyCsvParser/CsvRow.sp modules/TinyCsvParser/CsvOptions.sp modules/TinyCsvParser/CsvFieldRange.sp --profile release
```

程序应以 0 退出。它直接构造 `TinyCsvParser.Native.CsvRow`，读取 Count、记录位置、普通字段、反转义字段和缺失字段，并验证修改原始输入与 scratch 后，GetString 返回的 Utf16String 仍保留原值。

GetSpan 需要调用者 scratch；可先查询 GetSpanLength 后精确分配并复用。普通字段允许空 scratch。返回视图保守保护行的两个来源和 scratch，必须在最后使用后才能复用存储。GetString 则独立拥有精确长度的 UTF-16 存储。接口及与原始 C# 的区别见 [RFC 0061](../../docs/rfcs/0061-csv-row-owned-text.md)；它不是完整 TinyCsvParser 包或原始接口的无改动编译。
