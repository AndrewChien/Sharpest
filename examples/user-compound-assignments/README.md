# 用户运算符复合赋值

Distance 声明普通二元 +，可直接用于 +=，包括接口约束泛型及可空值。Counter 展示拥有值的原位更新：旧值移入运算函数，新值写回 counter，原有资源沿普通函数和赋值协议清理。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/user-compound-assignments/Program.sp --profile release
```

成功退出码为 0。泛型 Add 返回 void，保证 ref value 在正常返回时保持有效；没有 Copy 证明时直接返回 `value += other` 会移走刚写回的拥有结果。独立更新语句保留目标；按值取得拥有结果仍受移动规则约束。

目标接收者和索引只求一次。按值 Copy 左值先读取，in 输入保留借用；右侧不得使已保存的位置失效。用户运算符结果须能隐式转换到目标类型，不能借此应用任意显式窄化。完整契约见 [RFC 0177](../../docs/rfcs/0177-user-compound-assignments.md)。
