# 只读记录的方法重载

Point 展示实例方法重载、合成 Equals／Deconstruct 与用户重载共存、合成成员实现接口，以及显式 ToString 的不同签名。Box<T> 展示泛型替换后签名重合时，直接调用与开放方法体各自保持正确目标。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/record-overloads/Program.sp --profile release
```

成功退出码为 0。记录范围仍为 readonly record struct；精确替换合成相等／哈希入口继续拒绝；显式完整位置 Deconstruct 见 [RFC 0165](../../docs/rfcs/0165-explicit-record-deconstruct.md)，既有 ToString 覆写契约保持。完整规则见 [RFC 0164](../../docs/rfcs/0164-record-method-overloads.md)，基本泛型记录见 [RFC 0078](../../docs/rfcs/0078-generic-records.md)。
