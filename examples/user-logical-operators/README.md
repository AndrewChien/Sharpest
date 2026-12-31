# 用户真假判断与短路逻辑

Decision 的 true／false 区分确定为真、确定为假和仍待决定的值。pending 的两个判断均为 false，因此 && 继续求右侧。Choice 使用 in true／false 检查拥有对象；短路时直接转交左对象，继续时按值调用 &／| 并按普通规则释放资源。泛型 And 使用静态抽象接口，具体化后直接调用实际实现。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/user-logical-operators/Program.sp --profile release
```

成功退出码为 0。示例同时检查条件中的真假协议、&&／|| 选择、泛型拥有结果，以及短路时 Mark 完全不执行。

真假判断不会自动提供 bool 赋值转换或 !。存在 implicit bool 时，条件优先使用该转换；用户 &&／|| 先选择适用 &／|，再检查协议。真假运算符不自动可空提升。拥有输入若被按值真假函数消费，短路表达式便不能再索取该值，应使用合法的 in 判断；不会隐式复制或共享拥有者。

完整契约、借用结果和当前边界见 [RFC 0179](../../docs/rfcs/0179-user-logical-operators.md)。
