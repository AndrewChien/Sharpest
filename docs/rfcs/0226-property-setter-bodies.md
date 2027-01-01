# RFC 0226：用户 setter 函数体与简单赋值

状态：原型。为普通／泛型 class、可变 struct 的实例属性、静态属性，以及用户索引器提供用户 setter 函数体；多参数、其他按值类型及具名实参见 [RFC 0231](0231-indexer-arguments.md)。

## 声明与绑定

支持 `set { ... }` 和 `set => expression;`，可单独声明 set，或与带函数体的 get 配对；访问器顺序不限。setter 有一个隐式的按值参数 `value`，类型等于属性类型，返回 void。表达式体按表达式语句绑定，保留原语法树的导入、别名和源码位置。局部不能再次声明同名 `value`，索引器的下标参数也不能命名为 `value`。

属性可以是 public、internal 或 private；配对的 setter 可以省略访问修饰符，或使用现有 private/internal 缩窄规则。同一泛型定义的不同实例保留本类型的私有访问权限。静态属性可经类型名、类型别名、当前容器或 `using static` 写入。set-only 属性没有隐含 getter，不能读取；`nameof` 仍能识别声明。索引器不能通过普通成员名 `Item` 写入。

已有自动属性继续使用字段布局与原有写入规则；用户 setter 降低为直接函数调用，不创建隐含 backing field、委托或包装堆对象。配对的 public getter 仍可匹配现有只读接口契约；接口实例 setter 由 [RFC 0233](0233-interface-setters.md) 接续。

## 求值与赋值结果

`receiver[index] = value` 按接收者、下标、右侧、setter 函数体的顺序执行，各求值一次。简单赋值不调用 getter。实例接收者必须是稳定可写位置；class 临时接收者也须先保存。只读位置、迭代存储和活动冲突借用不能作为可写接收者。

复用普通调用的两阶段 ref 借用：先保留接收者位置，随后求实参，最后激活借用并调用。右侧可以在不冲突时读取接收者，但不能移动、替换或释放仍受保护的拥有根／容器。真实来源仍由既有所有权检查器分析，不通过复制接收者来绕过约束。

Copy 类型的赋值表达式具有属性类型，并在进入 setter 前保存传入值的独立快照。即使 setter 改写其局部 `value`，赋值表达式仍返回原传入值。

拥有值按值移动给 setter 一次；setter 可以存储、转交或丢弃参数，其未转交资源沿普通函数退出规则清理。覆盖已有拥有字段会释放旧资源。任意用户 setter 不保证存储传入值，因此拥有类型的赋值结果只能整体丢弃：支持独立语句、for 初始化／递增表达式、外层真实 `_ = ...`，以及返回 void 的表达式体。需要继续使用该结果时报告 SHP3014；不能借用一个假定存在的 backing field，也不能隐式复制已转交的资源。借用类型属性的 setter 声明目前报告 SHP3013。

## 当前边界

- 用户 setter 支持简单 `=`；可读的 Copy 属性另按 [RFC 0227](0227-copy-property-updates.md) 支持复合赋值与前后置增减。显式 T? 属性另按 [RFC 0229](0229-property-coalescing-assignment.md) 支持 `??=`，拥有结果只能整体丢弃。属性及用户索引器的解构写入见 [RFC 0236](0236-property-deconstruction-targets.md)；拥有类型的其他复合更新仍拒绝。
- 用户 setter 可按 [RFC 0228](0228-property-object-initializers.md) 用于对象初始化器，第一次调用前须补齐必需拥有字段。用户 init 函数体见 [RFC 0230](0230-init-accessor-bodies.md)，仅在初始化阶段调用并可直接写本类型 readonly 字段。成员声明初值、访问器属性、readonly setter、ref 返回属性的 setter，以及接口 init／静态 setter 尚未开放。
- 索引器按 [RFC 0231](0231-indexer-arguments.md) 支持一个或多个按值参数及具名实参；读取后更新要求 Copy 下标，重载及同声明访问器配对见 [RFC 0232](0232-indexer-overloads.md)；不支持静态或引用形参索引器。
- getter-only 与 ref 返回 getter 的原有规则保持；属性本身不因拥有 setter 而成为可供 ref/in/out 使用的位置。
- 本功能不增加生成程序的运行库机制；不据此推断整体性能、内存或相对 GC 的速度结论。

示例见 [用户 setter](../../examples/property-setter-bodies/README.md)。
