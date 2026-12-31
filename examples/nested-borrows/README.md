# 嵌套只读借用聚合

Message 内嵌两个 Row，Row 各自借用栈输入的一段只读视图。复制 Message 复制字段，不复制底层整数或分配环境；所有副本与派生字段继续保护完整来源。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/nested-borrows/Program.sp --profile release
```

成功退出码为0。输入使用显式 ReadOnlySpan，使两个切片共享读取同一存储；可写区间不相交证明仍未开放。构造后不能重新绑定借用字段，栈数据不能随消息返回到方法外。

契约见 [RFC 0151](../../docs/rfcs/0151-nested-readonly-borrowed-aggregates.md)，[Rust 对照](../../benchmarks/borrowed-aggregates/Nested.md)列出布局与实际生成代码的差异。
