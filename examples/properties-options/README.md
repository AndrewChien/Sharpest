# 静态只读属性与位置默认参数

运行 `dotnet run --project src/Sharpest.Cli -c Release -- run examples/properties-options/Program.sp --profile release`。

示例以静态 getter 生成预设，省略 bool/char? 可选位置参数，并验证无参数 new 仍产生值类型默认值。真实 CSV 选项见 `modules/TinyCsvParser/CsvOptions.sp`，语义见 [RFC 0051](../../docs/rfcs/0051-static-getters-record-defaults.md)。
