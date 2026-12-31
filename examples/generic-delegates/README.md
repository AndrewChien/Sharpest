# 泛型委托与回调推断

用户 `delegate T Transform<T>(T value)` 可以用作具体回调类型。泛型方法能从已有的用户委托、Func／Action 值推断类型参数；其他实参已确定所需类型时，可直接传入无捕获 lambda 或 static 方法组。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/generic-delegates/Program.sp --profile release
```

成功退出码为 0。示例覆盖回调值推断、延后绑定 lambda／方法组、泛型 ref 委托和从 Func 返回类型推断。泛型委托沿用单个 8 字节非空 Copy 函数指针，不增加包装对象；无约束的 T 仍可能拥有资源，回调参数按值移动。

支持既有 class／struct／unmanaged 与静态接口约束，不支持 in／out 泛型变型标记、泛型拥有类型内声明或捕获环境。推断目前需要已有实参类型，不从 lambda 体推断缺失的返回类型；泛型方法组可从已确定的目标委托形参推断自己的类型实参，示例的Apply(Identity, 7)无需显式写Identity<int>。契约见 [RFC 0141](../../docs/rfcs/0141-generic-delegates.md)和 [RFC 0144](../../docs/rfcs/0144-method-group-inference.md)，机器码见 [Rust 对照](../../benchmarks/delegates/README.md)。
