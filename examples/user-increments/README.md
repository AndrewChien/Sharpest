# 用户前置与后置增减

Count 声明 ++ 和 --，前后置共用相同函数，并支持可空提升及接口约束。Counter 声明 in 参数的 ++，借用旧对象产生新对象，后置表达式把旧对象转交 previous；两份独立所有者各自释放。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/user-increments/Program.sp --profile release
```

成功退出码为 0。Copy 后置结果保存旧快照，前置得到新结果，目标接收者和索引只求一次。泛型 Advance 使用独立更新语句，保留正常返回时的 ref 目标。

拥有类型的按值运算符可用于丢弃结果的 `value++;`，但它已消费旧值，不能再用 `old = value++;` 索取第二份所有者。合法 in 运算符可先产生新值，再转交旧值。拥有数组／视图元素仍不能按值移出，包含后置旧结果；可用 in 运算符的独立更新语句。

完整契约及支持边界见 [RFC 0178](../../docs/rfcs/0178-user-increment-operators.md)，复合赋值见[用户更新示例](../user-compound-assignments/README.md)。
