# 显式收回 List 备用容量

演示 List.TrimExcess 的阈值收缩、拥有元素保留、泛型包装、清空后释放和再使用。

在仓库根目录运行：

~~~powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/list-trim-excess/Program.sp
~~~

成功输出0。只有 Count 小于 floor(Capacity * 9 / 10) 才收缩到 Count；空集合也遵循取整规则，容量1时保持。收缩可能搬迁缓冲区，因此要求可写来源且没有活跃冲突借用。非空收缩使用重分配，拥有元素不克隆或提前清理。完整契约见 [RFC 0288](../../docs/rfcs/0288-list-trim-excess.md)。
