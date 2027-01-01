# 使用 Comparison 排序 Copy 元素

示例通过 `Comparison<Row>` 将 Copy 结构体先按 Key 降序、再按 Tag 升序排序，并对 List 复用同一比较器。bool 示例使用无捕获 lambda 将 true 放到前面。

从仓库根目录执行：

```powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/comparison-sort/Program.sp
```

成功返回0。比较器返回负／零／正数描述顺序，输入参数为值快照；不应以可能溢出的减法实现比较。排序本身不新增堆分配，比较器自己的分配仍按实际发生计数，排序不稳定。只支持无捕获比较器及非借用 Copy 元素，完整契约见 [RFC 0263](../../docs/rfcs/0263-comparison-sort.md)。
