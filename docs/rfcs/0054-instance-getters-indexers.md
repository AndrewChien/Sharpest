# RFC 0054：实例 getter 与整数索引器

状态：原型。扩展 RFC 0044/0051，不增加新词法。下文描述最初的按值 getter 子集；引用返回由 [RFC 0166](0166-reference-getters-indexers.md)接续，多参数、其他按值下标类型及具名实参由 [RFC 0231](0231-indexer-arguments.md)接续，索引器重载由 [RFC 0232](0232-indexer-overloads.md)接续。

普通 class/struct 支持表达式 getter、`get => expression`、单个带方法体的 get；索引器支持同样的形式和单个无属性、无修饰符、无默认值的 `int` 参数。每类型只允许一个索引器，默认成员名 Item 不得与其他字段、方法或属性冲突。属性保留 public/internal/private 可见性；静态 getter 的既有契约不变。readonly record 的显式 getter 接收者沿用只读效果；记录索引器尚未开放。

```csharp
struct Text {
    private char[] data;
    public readonly int Length => data.Length;
    public readonly char this[int index] => data[index];
}
```

实例 getter 默认独占借用接收者，与普通实例方法一致，允许显式副作用；struct 成员上的 C# `readonly` 修饰符将接收者声明为 `in`，冻结其传递负载。该修饰符不用于 class 或静态成员。只读声明由编译器验证，不根据某次函数体自动推断为公开效果。当前属性不接受 ReadOnlyReceiver 或其他属性标注；方法的原有协议保持不变。

getter 降低为带隐式接收者的普通函数调用，没有新增运行时包装、虚表或借用对象。接收者先求值，随后索引实参，各只执行一次；复用既有调用、两阶段借用、最后使用、所有权与正常清理。getter 是调用，不是可写字段位置，不能赋值、增减或作为 ref/in/out 位置。Copy 结果为值快照；拥有结果必须在方法体内合法构造、克隆或恢复接收者状态，不能通过只读 getter 暗中移出拥有字段。

返回 Span/ReadOnlySpan 按现有借用返回契约追溯实际来源和固定字段，不保守锁定不相交兄弟字段。来源仍须稳定：普通只读标量 getter 可借用临时拥有者并在完整表达式结束时清理；临时拥有者的借用返回调用仍被当前 SHP3010 规则拒绝，包括立即索引结果的写法。该限制与当前实例方法一致，后续需要单独的临时借用寿命证明。

本阶段不支持自动属性、属性初始化、set/init、ref/ref readonly getter、索引器重载、Range/Index、多实参或静态索引器、访问器属性/修饰符、接口与虚调用；不改变字段、数组和记录位置属性的既有规则。getter 不能作为 C ABI 接收者直接导出，继续通过 static 包装适配。

验证须覆盖 C#/HIR/native O0/O2 值、副作用和求值顺序、只读 in 调用、临时拥有者清理、返回视图最后使用与不相交字段、私有访问、全声明检查、非法写入和寿命逃逸。Rust 主对照及实际分配观察分别报告；普通函数降低不等于已证明零成本或总体性能达标。
