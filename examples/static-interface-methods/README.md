# 静态抽象接口方法

IFactory<T> 声明静态工厂 Create 和泛型方法 Echo。Make<T> 通过受接口约束的类型参数调用静态工厂，使用接口默认值 7；实现使用不同的参数名和默认值 70，不改变约束调用。Identity<C> 把接口泛型静态方法转换成精确匹配的 Func<int,int>，从目标形参推断方法类型参数。

在仓库根目录运行：

```powershell
dotnet run --project src/Sharpest.Cli -c Release -- run examples/static-interface-methods/Program.sp --profile release
```

成功退出码为 0。具体化后工厂为实现的直接调用，委托为函数指针；接口声明不产生运行时对象或方法表。拥有结果按既有规则转交及释放，接口约束本身不赋予 Copy 能力。

参见 [RFC 0170](../../docs/rfcs/0170-static-abstract-interface-methods.md)。静态抽象属性见 [RFC 0171](../../docs/rfcs/0171-static-abstract-interface-properties.md)，运算符见 [RFC 0173](../../docs/rfcs/0173-static-abstract-interface-operators.md)；默认接口实现仍待实现。
