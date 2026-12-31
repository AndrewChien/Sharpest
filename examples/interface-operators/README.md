# 静态抽象接口运算符

IArithmetic<T> 使用自身约束 where T : IArithmetic<T> 声明二元加法及一元取负。Distance 用普通 public static operator 实现；泛型 Add 和 Negate 的函数体按接口约束检查，具体化后直接调用 Distance 的实现。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/interface-operators/Program.sp --profile release
```

成功退出码为 0。Distance 仅包含 int，是可复制值；此例没有堆分配。非 Copy 输入的按值运算符会消费输入，in 参数用于只读借用；借用结果还需要在接口声明返回来源契约。

普通用户转换及其可空提升见[用户转换示例](../user-conversions/README.md)；静态抽象接口转换见[接口转换示例](../interface-conversions/README.md)；满足值类型资格的可空提升见[可空运算符示例](../lifted-user-operators/README.md)；接口泛型复合赋值见[用户更新示例](../user-compound-assignments/README.md)；接口前后置增减见[增减示例](../user-increments/README.md)；checked 运算符仍未开放。完整契约见 [RFC 0173](../../docs/rfcs/0173-static-abstract-interface-operators.md)。
