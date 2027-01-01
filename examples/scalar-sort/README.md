# 标量原地排序

演示可写 Span 切片和 List 的默认顺序 Sort，再使用 BinarySearch 查询。支持已有整数、char、bool 和 float／double；示例同时展示 unmanaged 泛型的标量具体化、无符号 byte 与 NaN／正负零顺序。

从仓库根目录执行：

```powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/scalar-sort/Program.sp
```

成功返回0。Sort 修改现有范围，不新增堆分配；List 仅排序 Count 有效前缀，容量不变。排序不稳定，相等 NaN／零的原始位模式保留但不保证相对次序；只读来源、一般结构体及自定义比较器尚未开放。契约见 [RFC 0262](../../docs/rfcs/0262-scalar-sort.md)。
