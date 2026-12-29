# init 自动属性

`get; init;` 允许对象初始化器与本类型构造函数的直接 `this` 目标赋值，构造结束后不能再写入。示例组合普通／泛型 class、readonly struct、拥有值构造后覆盖与只读属性访问；被覆盖的旧 Leaf 确定性释放。

```powershell
dotnet run --project src/Sharpest.Cli -c Release --no-build -- run examples/init-properties/Program.sp --profile release
```

成功退出码为 0。init 属性直接使用字段表示；拥有值读取遵守 Sharpest 的深只读投影和借用寿命规则。完整支持范围、权限和初始化约束见 [RFC 0099](../../docs/rfcs/0099-init-properties.md)。
