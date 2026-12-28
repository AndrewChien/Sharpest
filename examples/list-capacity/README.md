# 显式预留集合容量

先构造已有前缀，在后续批次大小确定后调用 `List<T>.EnsureCapacity(capacity)`，再逐项加入拥有元素。预留不改变 Count、不构造备用元素，也不提前释放已有元素；实际搬迁后使用新的数据地址。

```powershell
dotnet run --project src/Sharpest.Cli -c Release --no-build -- run examples/list-capacity/Program.sp --profile release
```

成功退出码为0。支持 `capacity:`，返回实际容量；已有容量足够时不缩容。负容量和分配失败沿用 panic 终止约定。活跃元素借用阻止预留调用，即使请求容量可能已经足够。完整契约见 [RFC 0093](../../docs/rfcs/0093-list-capacity.md)。
