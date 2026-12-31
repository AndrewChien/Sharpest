# 静态抽象接口转换

IDistance<T> 使用自身约束声明 int 到 T 的隐式转换，以及 T 到 int 的显式转换。Distance 用普通 public static implicit／explicit operator 实现；泛型 Create 和 Read 按接口契约检查，具体化后直接调用实现函数。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/interface-conversions/Program.sp --profile release
```

成功退出码为 0。Distance 仅含 int，是可复制值，此例无需堆分配。非 Copy 输入的按值转换会消费输入，in 参数用于只读借用；接口借用结果还须用 return 目标的 BorrowedFrom 声明来源。

带 struct／unmanaged 约束的值类型转换可使用现有可空提升规则。转换候选按接口转换规则查找，目标类型参数的隐式转换不搜索基接口；需要继承接口中的候选时使用显式强制转换。checked 声明、显式接口实现和默认实现仍未开放。完整契约见 [RFC 0175](../../docs/rfcs/0175-static-abstract-interface-conversions.md)。
