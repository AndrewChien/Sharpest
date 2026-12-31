# 接口方法重载

ISelect 展示接口与实现按不同顺序声明重载，以及约束调用保留接口参数名和默认值。IIdentity<V> 展示泛型接口签名替换；IByte 展示实现额外提供 int 重载后，开放模板仍选择接口的 byte 签名。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/interface-overloads/Program.sp --profile release
```

成功退出码为 0。接口约束调用具体化为直接实现调用。接口泛型方法、动态接口值、无关接口同名组的合并及属性／索引器重载仍未开放，见 [RFC 0161](../../docs/rfcs/0161-interface-method-overloads.md)；基础接口规则见 [RFC 0070](../../docs/rfcs/0070-static-interface-constraints.md)。
