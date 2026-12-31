# 用户运算符的可空提升

Distance 声明普通加法和一元取负。相同函数可用于 Distance?：有值时执行运算，任一输入为空时返回空结果。泛型 Add<T> 通过 struct 和 IAddition<T> 约束取得同样能力，具体化后调用原加法实现。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/lifted-user-operators/Program.sp --profile release
```

成功退出码为 0。Distance 是仅含 int 的 Copy 值，此例无需堆分配。操作数按源码顺序各求值一次，空值也不跳过另一个操作数的求值；只有实际运算函数会在空值时跳过。

相等提升返回 bool，两个空值相等；关系提升在任一输入为空时返回 false。按值拥有输入会消费，in 输入借用，未执行运算时仍清理已求值的拥有输入。显式声明可空参数的普通运算符保持自身行为。可空复合赋值见[用户更新示例](../user-compound-assignments/README.md)；前后置增减及提升见[增减示例](../user-increments/README.md)；checked 声明仍待实现，完整契约见 [RFC 0176](../../docs/rfcs/0176-lifted-user-operators.md)。
