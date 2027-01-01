# 用户属性的复合赋值与增减

可读、可写的 Copy 属性和现有 int 下标索引器支持适用复合赋值及前后置增减。示例展示 getter／setter 各调用一次、赋值结果与前后置快照，以及接收者、下标和右侧依次单次求值。解释和原生运行均应退出 0。

~~~powershell
dotnet run --project src/Sharpest.Cli -c Release -- interpret examples/property-updates/Program.sp

dotnet run --project src/Sharpest.Cli -c Release -- run examples/property-updates/Program.sp --profile release -o artifacts/property-updates.exe
~~~

运算和窄化复用普通位置规则，包含已有 checked、枚举、可空和用户 Copy 运算符。对象初始化器支持[简单 setter 赋值](../../docs/rfcs/0228-property-object-initializers.md)，初始化项仍不支持复合更新。显式 T? 属性的 `??=` 见 [RFC 0229](../../docs/rfcs/0229-property-coalescing-assignment.md)，拥有结果只能整体丢弃。拥有类型的其他复合更新和解构写入尚未开放；右侧再次可写借用同一接收者仍会发生借用冲突。语义与迁移边界见 [RFC 0227](../../docs/rfcs/0227-copy-property-updates.md)。
