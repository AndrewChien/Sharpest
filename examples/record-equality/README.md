# 只读记录自动相等接口

闭合 Copy 只读记录无需显式声明 `IEquatable<Self>`，即可使用已有 Array／Span／List 相等查询和受接口约束的泛型方法。示例同时演示后期具体化的 Box<int>、只读视图和 List.Remove。

在仓库根目录运行：

~~~powershell
dotnet run --project src/Sharpest.Cli -- interpret examples/record-equality/Program.sp
~~~

成功输出0。接口使用已有合成 Equals 和静态分派，不增加装箱或适配对象；含拥有字段的记录和含不透明类型参数的开放记录不自动获得此按值契约。记录字段比较仍沿既有结构规则。完整范围与迁移边界见 [RFC 0279](../../docs/rfcs/0279-record-equatable-contract.md)。
