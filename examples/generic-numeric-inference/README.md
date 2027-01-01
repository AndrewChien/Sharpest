# generic-numeric-inference

演示泛型方法从按值数值实参、已有委托和 lambda 输出推断类型，包含回调依赖和乱序具名实参的单次求值。成功时返回0。

从仓库根目录运行：

~~~powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/generic-numeric-inference/Program.sp

dotnet run --project src/Sharpest.Cli -- run examples/generic-numeric-inference/Program.sp --profile release
~~~

`First(7, 0d)` 选择 double；`Choose(false, 7, () => 0L)` 选择 long。`Func<double,double>` 可以与 int 实参共同确定 Apply 的 T 为 double，无须手动写 `<double>` 或将 `1` 改为 `1d`。

推断只在提供的类型依据中选择，不使用整数二元提升规则发明第三种类型。例如 `First(1, 1u)` 与 `First((byte)1, (sbyte)1)` 都没有合法候选，仍须显式选择类型或转换实参。显式 in/ref/out 实参、委托签名和容器元素继续精确匹配；不会为 int[] 与 double[] 生成隐式元素转换。

具体范围和拒绝边界见 [RFC 0254](../../docs/rfcs/0254-numeric-call-inference.md)。此示例展示语言绑定与求值行为，不承担 Rust 性能／内存对照。
