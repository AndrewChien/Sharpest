# numeric-clamp

演示 Math.Clamp 和基本类型 Clamp：整数边界、单精度区间、目标位宽无符号数、NaN、正负零和方法组。

从仓库根目录运行：

~~~powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/numeric-clamp/Program.sp

dotnet run --project src/Sharpest.Cli -- run examples/numeric-clamp/Program.sp --profile release
~~~

成功时退出0。min > max 会进入退出码70的 panic；本示例只执行正常路径。MathF 没有 Clamp，float 可用 Math.Clamp 的单精度重载或 float.Clamp。NaN 边界沿有序比较处理，不等同于自动替换为无穷。

具名参数、求值顺序、错误与浮点细则见 [RFC 0249](../../docs/rfcs/0249-numeric-clamp.md)。示例用于功能验证，不构成 Rust 性能／内存验收。
