# 默认顺序二分搜索

对已按默认顺序升序排列的 Span／ReadOnlySpan 和 List 进行二分查询。示例包含命中、取反插入点、切片相对下标、List Count 有效前缀、无符号 byte 以及 NaN／正负零排序。

在仓库根目录执行：

```powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/binary-search/Program.sp
```

成功返回0。Span 的具名参数是 `comparable:`，List 为 `item:`；未命中以负数表示，插入点由 `~result` 恢复。重复值命中不保证最前项，调用者负责维持升序；查询不排序或新增分配。

支持已有整数、char、bool 与 float／double，完整范围及借用规则见 [RFC 0261](../../docs/rfcs/0261-binary-search.md)。
