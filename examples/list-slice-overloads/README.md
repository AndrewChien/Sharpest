# 列表模式的 Slice 重载

Items 展示列表模式从 int／bool 重载中选择 `Slice(int,int)`，并在泛型接口约束具体化时保留目标。Box<T> 展示原始类型具体程度及模板保持；ReferenceItems 展示 ref 返回的拥有对象只作借用查询，原 Child 仍可使用。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/list-slice-overloads/Program.sp --profile release
```

成功退出码为 0。列表模式需要精确的非泛型、双按值 int 实例形状，不能以可选第三参、in 或泛型推断替代；引用结果也不能当成新拥有值转交。见 [RFC 0163](../../docs/rfcs/0163-list-slice-overloads.md) 和[基础列表模式](../../docs/rfcs/0134-list-patterns.md)。
