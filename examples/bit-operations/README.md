# bit-operations

演示 System.Numerics.BitOperations 的位统计、循环移位与二次幂工具：枚举位图中已设置的位置，计算容量和对数，处理负旋转偏移、零输入和无法表示的容量，并使用普通方法组和运行时视图初始化。成功时返回0。

从仓库根目录运行：

~~~powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/bit-operations/Program.sp

dotnet run --project src/Sharpest.Cli -- run examples/bit-operations/Program.sp --profile release
~~~

PopCount、LeadingZeroCount、TrailingZeroCount、Log2 返回 int。对零输入，前导／尾随零计数返回位宽，Log2 返回0，RoundUpToPowerOf2 返回0；容量超过最高可表示二次幂时也返回0。旋转偏移按值的位宽取模，负偏移沿相反方向旋转。

接口、类型和绑定边界见 [RFC 0256](../../docs/rfcs/0256-integer-bit-operations.md)。此示例用于演示功能，不承担 Rust 性能／内存对照。
