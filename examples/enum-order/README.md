# 枚举默认排序与二分查询

展示有符号枚举的负值顺序、ulong 枚举的高位无符号顺序、未命名值插入点、别名命中、List 范围以及 Array 查询的 unmanaged 具体化。

在仓库根目录执行：

```powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/enum-order/Program.sp
```

成功输出 0。排序使用底层整数数值顺序，与成员声明次序无关；List 范围返回完整容器的绝对下标或绝对插入点取反。查询窗口须已按相同顺序排列。

示例末尾的直接 Span 枚举 BinarySearch 是 Sharpest 扩展；C# 12 的对应 API 受泛型接口约束限制。Array／List 的共同部分可直接核对 C# 结果。详细契约见 [RFC 0277](../../docs/rfcs/0277-enum-default-order.md)。
