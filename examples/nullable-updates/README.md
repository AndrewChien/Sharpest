# 可空原位更新

`Program.sp` 演示可空复合赋值、前后置增减、byte 回绕、旧值快照、空输入跳过底层除零、bool? 三值逻辑、out 初始化、元素索引单次求值、ref 返回目标、自动属性和枚举。成功退出 0。

在仓库根目录构建编译器后运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release --no-build -- check examples/nullable-updates/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- interpret examples/nullable-updates/Program.sp
dotnet run --project src/Sharpest.Cli -c Release --no-build -- run examples/nullable-updates/Program.sp --profile release
```

目标位置和旧值各求一次，右侧始终执行，最后写回原位置。表达式返回独立的目标类型 T? 快照；后置增减返回旧值，前置增减和复合赋值返回新值。字段与集合元素沿用地址有效性及只读权限检查，不能在右侧释放来源或扩容原 List。

需要显式默认值时写 `default(int?)` 等形式。byte?／char? 的非移位窄化复合赋值要求右侧可隐式转成目标类型；一般可空数值转换仍未开放。完整规则见 [RFC 0123](../../docs/rfcs/0123-nullable-scalar-updates.md)。
