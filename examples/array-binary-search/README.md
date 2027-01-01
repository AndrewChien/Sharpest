# 有序数组默认顺序二分查询

示例使用 System.Array.BinarySearch 的完整／范围重载、具名参数重排、只读数组来源和 IComparable<T> 泛型。范围外元素不参与搜索；命中返回数组绝对下标，未命中返回绝对插入点的按位取反。

从仓库根目录执行：

```powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/array-binary-search/Program.sp
```

成功输出0。查询只共享借用来源，不消费或修改数组；调用后仍可继续使用。指定窗口须已按默认顺序排列，算法不扫描或修复有序性。范围名称为index／length，针值为value，允许末端零窗口。

当前元素须为Copy标量、[按底层整数比较的枚举](../../docs/rfcs/0277-enum-default-order.md)或IComparable<T>结构体；方法组转换、IComparer参数及拥有元素查询尚未开放。详见 [RFC 0276](../../docs/rfcs/0276-array-binary-search.md)。
