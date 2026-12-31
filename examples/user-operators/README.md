# 用户定义运算符

Distance 是含一个 int 的只读值记录。二元 + 生成距离之和，一元 - 返回方向相反的距离，使用现有 C# 的 public static operator 语法。输入为 Copy 值，函数直接调用，结果不需要堆对象。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/user-operators/Program.sp --profile release
```

成功退出码为 0。非 Copy 类型的按值运算符会消费输入，需要保留拥有值时可按普通函数规则声明 in 形参。接口运算符见[静态抽象接口运算符示例](../interface-operators/README.md)；普通用户转换见[用户转换示例](../user-conversions/README.md)；普通一元／二元运算符的可空提升见[可空运算符示例](../lifted-user-operators/README.md)；复合赋值见[用户更新示例](../user-compound-assignments/README.md)；前后置 ++/-- 见[增减示例](../user-increments/README.md)。完整契约见 [RFC 0172](../../docs/rfcs/0172-user-defined-operators.md)。
