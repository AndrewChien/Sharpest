# 静态抽象接口属性

IProfile<T> 声明 Default 工厂属性和返回无捕获委托的 Transform 属性。Create<T> 通过类型参数取得新的拥有配置；Apply<T> 读取委托属性后调用，示例将默认 Offset 3 转换为 7。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/static-interface-properties/Program.sp --profile release
```

成功退出码为 0。属性读取静态绑定到具体 getter，委托为函数指针。Default 每次读取创建独立对象，沿普通拥有规则释放，没有隐含缓存或单例。静态抽象 set/get-set 属性见 [RFC 0235](../../docs/rfcs/0235-static-abstract-interface-setters.md)；静态 init、静态索引器及默认接口实现仍待实现。

完整契约见 [RFC 0171](../../docs/rfcs/0171-static-abstract-interface-properties.md)。
