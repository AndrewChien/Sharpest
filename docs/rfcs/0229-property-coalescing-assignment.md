# RFC 0229：用户属性与索引器的空值合并赋值

状态：原型。扩展 [RFC 0226](0226-property-setter-bodies.md) 和 [RFC 0227](0227-copy-property-updates.md)，为具有 getter、setter 且类型为显式 `T?` 的用户属性／索引器提供 `??=`。

## 语法与求值

支持实例／静态属性、普通／泛型类型和用户索引器；多参数、具名实参及读取后更新所需的 Copy 下标规则见 [RFC 0231](0231-indexer-arguments.md)。属性及两个访问器均须满足原有访问权限；实例接收者仍须是稳定可写位置，set-only 属性无法读取旧值。

`receiver[index] ??= fallback` 按以下顺序执行：

1. 捕获接收者位置一次，求下标一次。
2. 调用 getter 一次，将返回的 `T?` 保存到内部局部。
3. 返回值非空时跳过右侧及 setter。
4. 返回值为空时求右侧一次，按既有可空规则转换后调用 setter 一次；即使右侧仍为 null，也调用 setter。

表达式结果类型沿用 [RFC 0120](0120-null-coalescing-assignment.md)：右侧绑定为 T 时结果为 T，绑定为 T? 或 null 时结果为 T?；default 和目标类型 new 使用负载 T 的上下文。不增加一般可空跨负载转换。Copy 结果在进入 setter 前保存快照，setter 改写其参数或保存其他值，不影响表达式结果。

~~~csharp
Cache cache = new();
int result = cache.Value ??= 7;
// 再次执行会重新调用 getter；仅当这次 getter 返回 null 时执行右侧和 setter。
int saved = cache.Value ??= Compute();
~~~

## 拥有结果

拥有型 T? 可以使用独立的 `??=` 语句、for 初始化／递增项、外层真实 `_ = ...` 和 void 表达式体。空分支只把右侧资源移动给 setter 一次；setter 可以保存、转交或释放参数。非空分支中，getter 返回的独立拥有值在内部作用域结束时正常释放，右侧资源不创建。

任意用户 setter 不保证保存传入值，属性也没有隐含 backing field。因此，拥有结果只能整体丢弃，不能赋给其他变量、传给其他参数或通过成员访问观察；这些用法报告 SHP3014。普通字段／自动属性在 RFC 0120 中定义的拥有结果观察契约不会自动适用于用户 setter。

右侧的移动、out 初始化及其他赋值只在空分支发生，不能作为之后无条件成立的事实。即使某次运行中 getter 返回非空，也必须静态检查右侧类型、权限和所有权。拥有 getter 本身继续遵守普通返回值规则，不允许隐式复制接收者持有的资源。

## 借用与实现

复用 HirPropertyUpdate 的接收者／下标捕获及两阶段 Ref 借用，通过 OnlyWhenNull 标记保留条件调用语义。getter 调用结束后，在同一接收者上建立新的保留阶段；仅空分支求右侧并激活 setter 调用，汇合后结束借用。接收者使用原位置的 ref 别名，不复制成新的拥有根。

内部 getter 返回值、可空测试、分支、Copy 结果快照、负载提取和拥有参数转交复用现有表示及指令。HIR 解释器实现相同的条件求值和作用域清理。不引入额外拥有对象分配、隐含属性存储或新的运行库机制。

右侧不能替换／释放接收者或使容器地址失效。当前用户 getter 默认申请 Ref，右侧再次调用同一接收者的可写 getter 仍可能报告 OWN2002，例如 `c.Value ??= c.Value`。

## 仍未开放

非 T? 用户属性、set-only 读取、用户属性的拥有结果继续使用、解构写入、拥有类型的其他复合更新、接口 init／静态 setter、访问器属性及静态索引器仍沿既有边界拒绝。接口实例访问器的 ??= 见 [RFC 0233](0233-interface-setters.md)。重载选择及 getter／setter 配对见 [RFC 0232](0232-indexer-overloads.md)。用户 init 函数体及构造阶段的 `??=` 见 [RFC 0230](0230-init-accessor-bodies.md)。对象初始化项仍只支持简单 `=`，不会因本 RFC 支持 `??=`。

示例见 [用户属性空值合并赋值](../../examples/property-coalescing/README.md)。本功能不构成总体性能、内存或编译速度验收。
