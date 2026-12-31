# 同类型构造链

Bundle 委托到 private 构造，其 Item 声明初值只执行一次，内外构造体依次把值加到 7。整条链只创建一个 Bundle 和一个 Leaf。Ticket 展示链中具名实参的源码求值顺序，trace 为 43。Reader 通过链转发数组借用，保持返回视图与原数组的来源关系。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/constructor-chains/Program.sp --profile release
```

成功退出码为 0。链实参不能读取正在构造的当前实例；直接及间接循环报 SHP3061。base 初始化器和继承仍未开放。

规则见 [RFC 0157](../../docs/rfcs/0157-this-constructor-chains.md)，初值与拥有覆盖规则见 [RFC 0100](../../docs/rfcs/0100-member-initializers.md)。
