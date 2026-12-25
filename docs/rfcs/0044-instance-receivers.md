# RFC 0044：直接实例调用与接收者效果

状态：原型。普通实例方法的效果遵循设计方案第 6.4 节。

`class` 和 `struct` 的普通实例方法默认独占借用接收者。方法体可使用 `this`、非限定字段名和非限定方法名；局部变量和参数优先于同名字段。调用使用 `value.Method(arguments)`，按接收者、各显式实参的顺序各求值一次。接收者和实参共同参与现有的两阶段借用、初始化、移动、恢复、最后使用和借用返回检查。

```csharp
using Sharpest.CompilerServices;

class Counter
{
    public int Value;
    public void Add(int amount) { Value += amount; }
    [ReadOnlyReceiver] public int Read() => Value;
}
```

`[ReadOnlyReceiver]` / `[ReadOnlyReceiverAttribute]` 属于 `Sharpest.CompilerServices` 协议。可通过该命名空间的普通 using、命名空间内名称或完整限定名称引用，包括 `global::` 前缀。属性只允许出现一次，没有参数和属性目标限定，并且只用于实例方法。其他方法属性继续拒绝。只读效果冻结接收者及其传递负载；不能写字段、建立可写视图、消费拥有字段、调用可写接收者方法，或将该来源交给 `ref/out`。编译器不根据某次实现体是否写入而隐式修改公开接收者效果。

编译器将接收者降低为第一个隐式参数：默认 `ref`，只读协议使用 `in`。所有权检查和内部借用 ABI 复用已有机制；这不改变外部 C ABI。实例方法不能直接导出，必须由受支持的 static 包装函数暴露。

`class this` 是不可替换的接收者：不能重新赋值、建立可写根引用、返回可写根引用或通过显式 `ref/out` 替换句柄。可修改其可写字段。`struct this` 可以赋值，但必须遵循拥有字段的移动与恢复规则。借用字段或视图返回继续追溯至隐式接收者来源；调用结束不转移对象所有权，也不隐式复制拥有字段。

当前直接调用按接收者的具体具名类型解析。尚无方法重载、继承、虚派发、接口、扩展方法、方法组、构造函数、自定义泛型或消费型接收者语法。按值实例 getter、单个 int 索引器和 struct readonly getter 已由 [RFC 0054](0054-instance-getters-indexers.md) 扩展。`Main` 仍必须为唯一无参 static int/void 方法。静态方法通过类型或非限定名称调用，不能通过值调用。可写临时接收者目前需先保存为局部；只读临时接收者可在完整表达式内借用，返回视图不能越过其拥有临时值的寿命。

这些规则允许通过工厂和普通方法迁移实例 API；不能据此宣称原始 C# 实例 API 均可不改编译。
