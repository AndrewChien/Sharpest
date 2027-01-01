# floating-math

演示 Math／MathF 的平方根、绝对值、符号、最小／最大值和四种取整，以及 NaN、正负零和方法组。Round 默认采用中点取偶：2.5 取2，3.5 取4。

从仓库根目录运行：

~~~powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/floating-math/Program.sp

dotnet run --project src/Sharpest.Cli -- run examples/floating-math/Program.sp --profile release
~~~

成功时退出0。MathF 保持单精度；Math.Sqrt／Floor／Ceiling／Truncate／Round 接收并返回 double，Math 的 Min／Max／Abs／Sign 另有 float 重载。Sign(NaN) 会触发退出码70的 panic；本示例只检查正常路径。

API、具名参数和数值边界见 [RFC 0248](../../docs/rfcs/0248-floating-math.md)。此示例用于演示功能，未承担 Rust 性能／内存对照。
