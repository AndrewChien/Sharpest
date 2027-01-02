# 从连续来源构造 List

演示List从数组／另一List复制构造、collection:／capacity:参数、Capacity与下标对象初始化，以及复制后的独立修改和逐项Add增长。

在仓库根目录运行：

~~~powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/list-construction/Program.sp
~~~

成功输出0。来源构造复制同类型Copy元素到独立存储，初始Count和Capacity等于来源有效长度；后续集合初始化项按原Add增长。拥有元素不隐式克隆，空的拥有集合仍可预留容量并显式Add。完整契约见 [RFC 0291](../../docs/rfcs/0291-list-construction.md)。
