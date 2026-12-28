# 清空后复用集合存储

四批拥有元素共用一个集合缓冲区。每批读取结束后调用 `List<T>.Clear()`，立即释放有效元素，将 Count 置0，保留容量以便下一批继续添加；最终退出时释放缓冲区。

```powershell
dotnet run --project src/Sharpest.Cli -c Release --no-build -- run examples/list-clear/Program.sp --profile release
```

成功退出码为0。活跃元素借用或视图阻止 Clear，只读来源不能清空；借用最后使用后可恢复权限。Clear 不缩容、不清零备用区域，区别于视图的 Clear 填入默认值。契约见 [RFC 0094](../../docs/rfcs/0094-list-clear.md)。
