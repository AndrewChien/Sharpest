# 泛型只读位置记录

`Program.sp` 演示 `readonly record struct Field<T>`、泛型工厂、`where T : unmanaged`、Copy `with` 及拥有字符串的借用式相等／哈希。成功退出码为0。

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- build examples/generic-records/Program.sp --profile release -o artifacts/generic-records.exe
./artifacts/generic-records.exe
```

`Field<int>` 可复制，`Field<string>` 按拥有值移动并在离开作用域时清理字符串。读取拥有位置属性只得到只读访问，不能把其中的拥有对象移出。`Pair<T>` 的 unmanaged 约束允许模板里的 Copy 更新，但不赋予不透明 T 相等／哈希能力；比较支持在符合既有成员规则的具体记录上合成。

拥有记录的 `with`／解构、可写记录及 record class 尚未开放。完整契约见 [RFC 0078](../../docs/rfcs/0078-generic-records.md)，资源和 Rust 对照见[验证记录](../../docs/2026-12-27-泛型记录.md)。
