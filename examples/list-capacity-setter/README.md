# 精确设置 List 容量

演示List.Capacity的精确设置、拥有元素保留、无约束泛型包装器、复合赋值和前后置结果，以及清空后释放备用缓冲区并重新使用。

在仓库根目录运行：

~~~powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/list-capacity-setter/Program.sp
~~~

成功输出0。新容量不能小于Count；相同容量不调整存储，空集合可设为0以释放备用缓冲区。调整可能搬迁存储，要求可写来源且没有活跃冲突借用；拥有元素不克隆或提前清理。完整契约见 [RFC 0290](../../docs/rfcs/0290-list-capacity-setter.md)。
