# 显式构造空拥有数组

示例使用 System.Array.Empty<T>()、类型别名、外层泛型和方法组构造空数组。Owner 无需提供无参构造；空数组不会构造元素或分配缓冲区。

从仓库根目录执行：

```powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/array-empty/Program.sp
```

成功输出 0。结果遵守普通数组的移动与借用规则；建立视图前先保存数组所有者，空数组仍不能在移动后使用旧变量或读取元素。

门面由内嵌 Sharpest 源码实现，不引入 CLR 数组对象或每类型缓存。完整支持范围及与 .NET 对象身份的边界见 [RFC 0273](../../docs/rfcs/0273-array-empty.md)。
