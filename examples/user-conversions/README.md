# 用户定义类型转换

Distance 使用现有 C# 的 public static implicit／explicit operator 语法：int 可隐式构造距离，提取 int 时显式强制转换。int? 到 Distance? 复用转换的可空提升形式；有值时调用转换，无值时保留 null。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/user-conversions/Program.sp --profile release
```

成功退出码为 0。Distance 是仅含 int 的 Copy 值，此例无需堆分配。非 Copy 输入按值转换时会移动，需要保留输入时可声明 in 参数；借用结果沿普通函数的来源检查。

支持普通及泛型拥有类型中的转换，开放泛型体保留已选声明。静态抽象接口转换见[接口转换示例](../interface-conversions/README.md)；checked 转换及连续两个用户转换仍未开放；普通一元／二元运算符的可空提升另见[可空运算符示例](../lifted-user-operators/README.md)。完整契约见 [RFC 0174](../../docs/rfcs/0174-user-defined-conversions.md)。
