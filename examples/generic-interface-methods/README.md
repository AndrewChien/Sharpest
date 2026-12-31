# 泛型接口方法

IBufferAccess.Element<T> 从视图中返回一个元素引用。实现使用不同的方法类型参数名、形参名和默认下标；First<C,V> 通过接口约束调用，使用接口的 values 名称及默认下标 0，因此返回 7。编译器根据具体 C 和 V 生成实现的直接调用，引用保持数组来源。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/generic-interface-methods/Program.sp --profile release
```

成功退出码为 0。类型参数本身不赋予 Copy 或 default 能力，接口约束也不延长底层存储寿命。参见 [RFC 0169](../../docs/rfcs/0169-generic-interface-methods.md)及[接口借用契约](../../docs/rfcs/0075-interface-borrow-contracts.md)。
