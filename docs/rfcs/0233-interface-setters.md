# RFC 0233：接口实例 setter 与泛型静态分派

状态：原型。扩展 [RFC 0072](0072-interface-getters-field-mapping.md) 的接口属性、[RFC 0226](0226-property-setter-bodies.md) 至 [RFC 0230](0230-init-accessor-bodies.md) 的访问器调用，以及 [RFC 0232](0232-indexer-overloads.md) 的索引器重载。

## 声明和实现

普通／泛型接口支持无函数体的实例 `set;`，可以独立声明，也可与 `get;` 配对。普通属性和已有按值参数索引器使用相同规则，索引器可重载。

```csharp
interface IValue
{
    int Value { get; set; }
}

struct Counter : IValue
{
    public int Value { get; set; }
}

static int Add<T>(ref T counter) where T : IValue => counter.Value += 4;
```

实现必须为真正的 public 实例属性／索引器，值类型、下标类型、数量及模式精确匹配。自定义 setter 和自动 get/set 属性均可实现写契约；不能由普通字段、同名方法、static 成员、只读属性、init、private/internal setter 代替。声明了 get/set 时，两个访问器分别满足契约；自动属性的按值 getter 仍要求 Copy，拥有值的 setter 可以独立实现 set-only 接口。

接口访问器不能含函数体、属性标注或收窄访问修饰符。接口 init 及受构造约束的泛型对象初始化由 [RFC 0234](0234-interface-init-initializers.md) 接续；static abstract setter 由 [RFC 0235](0235-static-abstract-interface-setters.md) 接续，静态索引器、默认实现及显式接口实现继续未开放。ReadOnlyReceiver 不能用于带 setter 的声明；写访问器始终需要独占接收者。

## 开放体与调用

`where T : IContract` 下的写入只使用接口声明的能力，不能因为后来的具体实现恰好含 setter 就放宽开放体。set-only 契约不能读取或读取后更新；get-only 契约不能普通写入。ref getter 的既有可写位置语义保持。

支持简单赋值、适用 Copy 值的复合赋值及前后置增减，以及显式可空值的 `??=`。沿已有访问器规则保存接收者和下标，先求接收者、再按源码顺序求下标及转换、最后求右侧；getter／setter 各在需要时调用一次。Copy 赋值结果保存快照，setter 修改其局部 value 不改变赋值表达式结果。拥有参数只移动一次，拥有赋值或 `??=` 结果只能整体丢弃；自动属性覆盖继续释放旧资源。

接收者可写性、稳定位置和借用冲突在开放体中检查，in 接收者不能调用 setter。持有接收者写目标时，右侧不能再次独占借用同一拥有者。拥有／借用下标需要在 getter 与 setter 之间重复使用时仍拒绝，不增加隐式复制。

## 重载、继承与具体化

索引器按下标选择整个声明，所需访问器与赋值右侧不参与选择。最佳匹配缺少 getter／setter 时不能回退；读取后更新严格配对同一声明的两个访问器。接口继承沿既有按可见名称遮蔽规则，派生的 get-only 或 set-only 声明不会自动拼接祖先访问器；菱形继承去重，无关接口同名成员仍报告 SHP3042。

开放体保存选中 setter 的接口契约与下标位置映射。具体化按原契约匹配 public 实现，参数改名、重载顺序不同及额外重载均不能改变原选择。泛型代入使多个下标签名重合时，先匹配开放声明，再定位具体访问器。getter 与 setter 的绑定记录独立保存，避免更新表达式中的读写阶段相互覆盖。

自动属性的写契约在具体化后恢复为已有字段赋值，自定义 setter 恢复为直接函数调用；更新分别复用已有字段或用户属性更新路径。约束签名和接口类型仅供分析，不进入最终可执行 HIR；不为接口写入增加装箱、方法表、接口对象头或运行库泛型字典。

## 边界与验收

动态接口值／借用、默认实现和显式接口实现尚未开放。拥有自动属性的按值 getter 仍不能隐式复制资源，接口属性及索引器的解构 setter 目标见 [RFC 0236](0236-property-deconstruction-targets.md)；拥有类型的其他复合更新和借用类型 setter 保持原边界。

验证应覆盖属性及重载索引器的读写配对、具名求值顺序、结果快照、自动属性与自定义 setter、拥有参数及覆盖释放、泛型与接口继承、签名合流、未使用非法实现、接收者权限和借用冲突。原生检查限定为与改动直接相关的短用例，完整性能、内存和编译速度仍以 Rust 为主对照独立验收。

可运行代码见[接口 setter 示例](../../examples/interface-setters/README.md)，实际验证与修正记录见[进度](../进度.md)。
