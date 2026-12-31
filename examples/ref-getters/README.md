# 引用返回属性与索引器

Cell<T>.Current 返回 First 的可写引用；只读整数索引器在两个固定字段之间选择。接口显式声明借用来自 this，泛型函数在具体化后直接调用实际 getter。Main 演示 ref 局部、引用目标赋值和 ref readonly 局部。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/ref-getters/Program.sp --profile release
```

成功退出码为 0。借用结果的最后使用结束前不能使来源失效；接口契约保守保护整个接收者。本示例索引器使用固定字段；动态数组／Span 元素的引用返回另见 [RFC 0167](../../docs/rfcs/0167-element-reference-returns.md)。参见 [RFC 0166](../../docs/rfcs/0166-reference-getters-indexers.md)和[接口来源契约](../../docs/rfcs/0075-interface-borrow-contracts.md)。
