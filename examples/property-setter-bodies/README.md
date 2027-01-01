# 用户 setter 函数体

属性和单个 int 下标索引器可声明 `set { ... }` 或 `set => expression;`。示例检查 Copy 赋值结果快照、接收者／下标／右侧的单次顺序求值，以及拥有参数存储和旧资源替换。解释与原生运行均应退出 0。

~~~powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/property-setter-bodies/Program.sp

dotnet run --project src/Sharpest.Cli -c Release -- run examples/property-setter-bodies/Program.sp --profile release -o artifacts/property-setter-bodies.exe
~~~

setter 内的 `value` 是按值参数；修改它不改变外部赋值表达式已经保存的 Copy 结果。拥有参数只能转交一次，拥有类型赋值结果仅能丢弃。示例通过 `Item` 字段初始化对象，再调用 set-only 属性替换它。

可读的 Copy 属性还可使用[复合赋值与增减](../../docs/rfcs/0227-copy-property-updates.md)。对象初始化器中的简单赋值见 [RFC 0228](../../docs/rfcs/0228-property-object-initializers.md)，调用 setter 前须补齐必需拥有字段。显式 T? 属性的 `??=` 见 [RFC 0229](../../docs/rfcs/0229-property-coalescing-assignment.md)，拥有结果只能整体丢弃。拥有类型的其他复合更新和解构写入尚未开放；普通赋值接收者须先保存在稳定可写位置。完整规则见 [RFC 0226](../../docs/rfcs/0226-property-setter-bodies.md)。
