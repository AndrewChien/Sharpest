# 普通静态与实例方法重载

Counter.Add 根据 int／bool 实参选择实例方法；Map 根据委托的形参选择静态方法地址。Read 根据元组元素选择，并在确定目标后绑定上下文 new、移交 Leaf 所有权。Ranked 展示直接调用与开放泛型模板中的选择可以不同：Forward<int> 保持模板已经选定的 T 形参声明。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/method-overloads/Program.sp --profile release
```

成功退出码为 0。泛型方法重载见 [RFC 0159](../../docs/rfcs/0159-generic-method-overloads.md)；扩展重载见 [RFC 0160](../../docs/rfcs/0160-extension-method-overloads.md)；接口方法重载见 [RFC 0161](../../docs/rfcs/0161-interface-method-overloads.md)；只读记录重载见 [RFC 0164](../../docs/rfcs/0164-record-method-overloads.md)；局部函数的重载仍未开放；隐式 Deconstruct 重载见 [RFC 0162](../../docs/rfcs/0162-deconstruct-overloads.md)；列表 Slice 重载见 [RFC 0163](../../docs/rfcs/0163-list-slice-overloads.md)。原生导出遇到同名方法组时需要提供名称唯一的包装函数。

规则见 [RFC 0158](../../docs/rfcs/0158-ordinary-method-overloads.md)，共享转换和元组规则见 [RFC 0155](../../docs/rfcs/0155-constructor-overload-conversions.md)、[RFC 0156](../../docs/rfcs/0156-constructor-tuple-arguments.md)。
