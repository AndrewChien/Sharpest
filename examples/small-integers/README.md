# 8／16 位整数

示例组合 sbyte、short、ushort 的记录字段、数组、静态只读视图、可空增减、List 搜索及十进制插值。解释结果和原生退出码均应为 0。

在仓库根目录运行：

~~~powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/small-integers/Program.sp

dotnet run --project src/Sharpest.Cli -c Release -- run examples/small-integers/Program.sp --profile release -o artifacts/small-integers.exe
~~~

sbyte 元素存储为 1 B，short／ushort 为 2 B；字段仍按目标对齐规则布局。sbyte／short 转成 int 时符号扩展，ushort 零扩展。普通算术先提升为 int，赋回较窄类型遵守转换与 checked／unchecked 规则。

这些内部类型尚未加入直接 C 导出 ABI；作为枚举底层类型的范围见 [RFC 0210](../../docs/rfcs/0210-small-enum-underlying-types.md)。完整范围见 [RFC 0209](../../docs/rfcs/0209-small-integers.md)。
