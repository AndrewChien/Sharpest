# 泛型方法重载

Rank 混合泛型与非泛型声明：直接 int 调用及相同签名的委托选择非泛型方法，显式 Rank<int> 选择泛型方法。Forward 保持在开放模板中已经选定的泛型声明。Mapper 展示实例泛型重载，Transfer 展示推断后通过 out var 转交拥有对象。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/generic-overloads/Program.sp --profile release
```

成功退出码为 0。只读记录重载见 [RFC 0164](../../docs/rfcs/0164-record-method-overloads.md)；局部函数重载及跨目标完整上下文推断仍有限制；接口非泛型方法与实现类型的重载见 [RFC 0161](../../docs/rfcs/0161-interface-method-overloads.md)；扩展重载见 [RFC 0160](../../docs/rfcs/0160-extension-method-overloads.md)。规则见 [RFC 0159](../../docs/rfcs/0159-generic-method-overloads.md)，基础转换规则见 [RFC 0158](../../docs/rfcs/0158-ordinary-method-overloads.md)。
