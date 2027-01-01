# float-bits

演示 System.BitConverter 的 float／double 原始位转换：有符号与无符号整数表示、负零、次正规数、NaN 符号与载荷、相邻值查询，以及普通方法组和运行时视图初始化。成功时返回0。

从仓库根目录运行：

~~~powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/float-bits/Program.sp

dotnet run --project src/Sharpest.Cli -- run examples/float-bits/Program.sp --profile release
~~~

`SingleToUInt32Bits(1f)` 得到 `0x3f800000u`，而数值转换 `(uint)1f` 得到1；反向转换同样重新解释位模式。checked 不改变这些 API 的位保留规则。NaN 的保留承诺限定于位转换和已明确支持的相邻值查询，不延伸至普通浮点算术。

八个接口的精确签名、语言常量限制与尚未开放的 BitConverter API 见 [RFC 0255](../../docs/rfcs/0255-floating-bit-conversions.md)。此示例展示语言功能，不承担 Rust 性能／内存对照。
