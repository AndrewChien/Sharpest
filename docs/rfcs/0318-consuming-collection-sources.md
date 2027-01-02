# RFC 0318：集合的显式消费迭代器来源

状态：已实现数组／List集合展开及List构造、AddRange、InsertRange的OwnedIterator来源。扩展[RFC 0019](0019-consuming-iteration.md)和[RFC 0314](0314-pattern-collection-spreads.md)至[RFC 0317](0317-pattern-list-insert-range.md)，对应根设计第6.7节所有权及第8.3节集合。

## 入口与元素

~~~csharp
Item[] input = [new Item { Value = 1 }, new Item { Value = 2 }];
List<Item> values = new(input.IntoIter());
values.AddRange(new Item[] { new Item { Value = 3 } }.IntoIter());
values.InsertRange(1, new Item[] { new Item { Value = 7 } }.IntoIter());
Item[] result = [..values.IntoIter()];
~~~

四类入口直接识别内建OwnedIterator<T>并消费它；来源可以是局部、字段、按值返回或IntoIter结果，仍只求值一次。数组／List直接作为连续来源时保留Copy复制规则，显式IntoIter才转交原集合所有权。没有自动克隆、接口适配、装箱或额外枚举器对象。

List构造、AddRange和InsertRange要求迭代元素与目标保持严格类型身份，包括只差元组项名；不加入数值、可空或用户逐元素转换。集合表达式展开复用原有隐式元素转换，可数值拓宽或消费独立拥有元素进行用户转换；重载适用性使用真实迭代元素类型，不以目标倒推来源。

每轮复用原消费foreach：先取得当前元素并推进游标，再执行转换／转交。Copy元素取值，拥有元素移动到目标或转换；每轮只清理仍持有的资源。迭代器耗尽后释放原基地址，不再次清理已转交前缀。未使用的List备用容量不成为迭代元素。

## 已知长度与存储

消费入口先把迭代器移动到私有拥有局部，读取精确剩余长度length-next；不增加公开Length／Count、Next、MoveNext或Current API。迭代器原16 B布局和0 <= next <= length不变量保持。

目标当前Count为n、来源剩余m项，在取第一项前以checked int计算n+m并调用一次既有EnsureCapacity。既有容量充足时不分配／重分配；不足时沿原增长策略预留完整所需空间，包括首次最小容量和翻倍规则。此来源的逐项Add沿原安全检查执行，正常转交不再因容量不足而增长。空来源不增加目标缓冲区分配，零大小元素只改逻辑状态。

目标使用自己的缓冲区，转交过程中来源缓冲区仍存活，耗尽后释放；这里的元素转交不等于把来源缓冲区直接接管为目标。原生不新建中间元素数组或收集List；集合表达式仍使用它已有的唯一私有结果构建器，混合普通项、连续项、用户枚举和消费项按源码顺序进入该构建器。

- 普通List构造保留EnsureCapacity所得容量，之后再执行现有初始化器。
- AddRange保留原前缀并直接追加；InsertRange复用RFC 0317的枚举前下标检查及追加后的线性原地调整，均不最终缩容。
- List集合表达式仍最终设Capacity=Count；数组集合表达式仍由IntoArray消费结果构建器，必要时可能重分配缩容。整个混合表达式可能因其他项增长或最终缩容，不能把单个来源一次预留写成整个表达式一次分配。

长度溢出、OOM及用户panic沿原进程终止契约；不新增回滚、可恢复错误或异常展开。

## 权限、实参和泛型

来源及底层原集合在显式转交后不可再用；重复展开／再次传入报告现有移动错误。in／ref readonly不能消费，ref输入必须在所有正常返回前恢复。来源的活跃借用与冲突移动、目标借用与来源求值冲突均沿已有规则拒绝，不能通过value.AddRange(value.IntoIter())或InsertRange变相消费被预留目标。

AddRange／InsertRange沿原两阶段目标独占借用，覆盖全部实参求值、预留、转交及最终调整。具名实参按源码顺序各求一次；先求来源不能被后项移动或失效，下标快照及空来源下标检查保持。临时拥有者在完整调用／初始化器内保持，隐藏循环不提前清理外层结果或其他参数。

显式OwnedIterator<T>形状的泛型体采用内建消费路径。开放S类型参数若已选择用户实例／扩展枚举协议，具体化为OwnedIterator也保持该选择，不因新内建分支重选。例如已选this in扩展仍保留来源；同一迭代器之后可以按原规则显式消费。元素转换与来源调用保留各自选择位置。

## 表示、边界与短验证

BindCollectionIteration在消费与静态用户模式之间选择。消费形状复用HirDeclare、内部HirArrayLength、checked HirBinary、HirListEnsureCapacity和HirForEach；原生LirArrayLength对迭代器读取length-next，解释器独立读取RuntimeIterator。原有确定赋值、借用返回、所有权和区间分析继续覆盖这些节点，不新增HIR／LIR指令或目标运行时函数。

数组／List是本RFC的展开目标；Span／ReadOnlySpan展开继续报告SHP3056，不隐式回退到堆。动态接口、异步、可恢复迭代会话和用户长度提示仍独立推进；内建迭代器不因此获得GetEnumerator或公开长度属性。

短检查覆盖四类入口、拥有元素和转换、精确预留、增长／空／零大小、字段、泛型选择保持、实参顺序和借用拒绝；只安排一个限时优化原生程序联合核对完整字段与释放顺序。实际失败／补跑及范围见[进度](../进度.md)，可运行输入见[consuming-collections](../../examples/consuming-collections/README.md)。Rust仍为性能、内存及代码质量主对照，本轮没有进行长性能校准或总体目标验收。
