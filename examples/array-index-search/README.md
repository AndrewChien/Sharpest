# 数组首末匹配查询

展示 System.Array.IndexOf／LastIndexOf 的完整与范围重载、绝对下标、具名重排、空数组反向边界，以及 IEquatable<T> 结构体的泛型查询。

在仓库根目录执行：

```powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/array-index-search/Program.sp
```

成功输出0。数组不必有序；IndexOf 返回首个匹配，LastIndexOf 返回末个匹配，无匹配返回 -1。范围参数名为 startIndex／count，反向起点包含在范围内；空数组的反向起点允许 -1 或0，数量必须为0。

查询共享借用来源，不消费或修改数组；当前元素须为 Copy 标量、枚举或名义 IEquatable<T> 结构体。完整契约与迁移边界见 [RFC 0278](../../docs/rfcs/0278-array-index-search.md)。
