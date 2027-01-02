# RFC 0309：引用Current与自定义ref foreach

状态：已实现同步引用元素枚举。扩展[RFC 0307](0307-pattern-foreach.md)和[接口约束枚举](0308-constrained-pattern-foreach.md)，复用[引用getter](0166-reference-getters-indexers.md)、[动态元素引用来源](0167-element-reference-returns.md)及既有引用局部规则；对应根设计第6.2节借用规则与第8.3节静态枚举器。

## Current结果与循环头

用户枚举器的Current可声明为按值、ref T或ref readonly T。普通、泛型拥有者及接口约束类型参数均可使用引用结果；普通显式循环变量类型按[RFC 0313](0313-foreach-value-conversions.md)使用已有cast规则，var沿用元素类型；ref／ref readonly头部仍须精确匹配。

| Current返回模式 | 普通foreach | ref foreach | ref readonly foreach |
| --- | --- | --- | --- |
| 按值T | Copy值复制；独立拥有结果移动 | 拒绝SHP3017 | 拒绝SHP3017 |
| ref T | Copy值复制；拥有值共享只读借用 | 可写借用 | 共享只读借用 |
| ref readonly T | Copy值复制；拥有值共享只读借用 | 拒绝SHP3006 | 共享只读借用 |

Current仍须为public可读实例属性。按值的Copy自动属性继续可用，但不能提供ref地址；拥有自动属性投影也不能隐式移出。借用视图或借用聚合按值Current按[RFC 0312](0312-borrowed-current-foreach.md)接通，ref Span／ref借用聚合句柄仍未开放。MoveNext和GetEnumerator的成员形状保持原契约。

## 单次求值和每轮借用

每次MoveNext成功后只调用一次Current。按值模式初始化普通值局部；引用模式复用普通HirBorrowArgument与引用局部声明，保存getter返回的实际地址。可写循环变量的赋值、复合赋值、增减、字段访问及合法ref替换操作均写入该地址，不再次调用Current或从来源路径重算指针。

来源求值一次、GetEnumerator调用一次、同一枚举器槽持续推进的规则保持。每轮头部和循环体形成独立作用域，正常结束、continue、break和return沿既有借用／清理路径结束本轮；下一次MoveNext前不存在上一轮仍活跃的用户迭代借用。引用来源必须通过正常逃逸分析，不能把隐式枚举器局部的元素引用返回到循环之外。

普通foreach的Copy迭代变量仍不可赋值；ref readonly变量不能升级为可写ref，也不能修改其深层拥有负载。普通foreach遇到拥有型引用元素时与内建数组／视图保持一致，采用共享只读借用，保留原拥有者，不隐式复制或移动元素。动态数组／视图元素不能通过Current绕过SHP3014移动限制；使用既有ref函数在全部正常返回路径恢复有效值的替换方式。

## 声明解构和资源

普通声明解构foreach也可读取引用Current。Copy输入按值快照后沿既有元组／Deconstruct绑定；拥有输入沿共享借用展开，Copy叶复制、拥有叶只读借用。方法产生的独立out拥有结果仍由相应循环变量负责。原输入中的丢弃字段继续归枚举器所有，不能在头部临时量退出时误释放。

引用迭代变量本身不成为新拥有者。拥有枚举器及其数组／对象字段继续由统一drop清理；class枚举器的IDisposable钩子可观察循环实际写回后的元素。提前退出只结束借用，再按原规则清理枚举器及来源临时量，不新增引用包装对象或元素有效位图。panic继续为致命终止，不承诺释放展开。

## 接口契约和范围

接口引用Current按既有规则在属性上声明BorrowedFrom来源，例如[BorrowedFrom("this")] ref T Current { get; }。返回模式、类型、接收者效果和来源承诺分别检查；ref readonly结果本身不意味着getter接收者只读。开放模板保存已选属性契约，具体化沿完整签名匹配实际getter，ref和ref readonly实现不能互相替代。

GetEnumerator按值返回命名枚举器，或具有相应接口约束的类型参数；借用聚合枚举器按[RFC 0311](0311-borrowed-pattern-foreach.md)接通。本功能不允许枚举器暗中保存对来源的未经检查借用；用户定义的GetEnumerator若显式取走拥有缓冲区，须按原所有权规则恢复其借用接收者。示例中的来源变空是其函数体显式实现的转交效果，不是foreach对所有来源新增的隐式消费行为。

扩展GetEnumerator见[RFC 0310](0310-extension-pattern-foreach.md)；借用聚合枚举器见[RFC 0311](0311-borrowed-pattern-foreach.md)；异步、接口值／动态IEnumerable和struct释放钩子继续独立推进；ref解构foreach及已有变量解构头部没有开放。没有新增HIR／LIR指令、运行时借用表、接口分派、装箱或遍历堆包装。按值Current已有的独立拥有输出行为保持。

## 必要验证

短测试核对C#共同值语义、Copy快照／写回、ref readonly限制、来源转交与空输入、break／continue／return／嵌套、别名、泛型ref T与接口契约、元组／方法解构、拥有元素替换和禁止移动、引用逃逸及getter每轮单次调用。资源模型另核对引用不新增拥有者、分配与释放平衡。一个release原生程序同时运行struct和class枚举器，核对实际数组写回、释放钩子输出与退出值；相关旧模式仅做定向回归。

示例见[ref-pattern-foreach](../../examples/ref-pattern-foreach/README.md)，实际批次、失败修正与范围在[进度](../进度.md)。未进行全仓回归、旧原生矩阵、长性能校准、RSS或Rust计时；直接地址、局部资源计数和功能通过不等于Rust性能／内存／编译速度验收。
