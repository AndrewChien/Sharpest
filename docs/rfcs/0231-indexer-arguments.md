# RFC 0231：用户索引器的多参数与具名实参

状态：原型。扩展 [RFC 0054](0054-instance-getters-indexers.md)、[RFC 0072](0072-interface-getters-field-mapping.md) 和 [RFC 0226](0226-property-setter-bodies.md) 至 [RFC 0230](0230-init-accessor-bodies.md) 的用户索引器参数范围。

## 声明和绑定

形参由原来的单个 int 扩为一个或多个已有合法类型的按值参数。支持标量、枚举、Copy struct／元组、泛型参数、拥有值及借用视图，沿普通调用的类型转换、所有权和借用规则处理。参数名不得重复；带 setter／init 的索引器参数不能命名为 value。参数上的 ref/in/out、params、属性和默认值仍不开放。

getter、setter、init、ref／ref readonly getter，以及已有的按值视图返回形式均使用同一参数绑定。get-only 接口索引器支持相同声明范围，实现须按原有规则精确匹配类型、数量及模式；接口实例 setter 由 [RFC 0233](0233-interface-setters.md) 接续，接口 init 与泛型对象初始化由 [RFC 0234](0234-interface-init-initializers.md) 接续；静态抽象 setter 由 [RFC 0235](0235-static-abstract-interface-setters.md) 接续。

~~~csharp
struct Grid
{
    public int Stored;
    public int this[int row, int column]
    {
        get => Stored;
        set => Stored = value + row + column;
    }
}
Grid grid = new();
grid[column: 2, row: 1] = 4;
int result = grid[row: 1, column: 2] += 3;
~~~

实参支持位置、具名及普通调用已有的合法混用。未知名称、重复名称、乱序具名之后的位置实参报告 SHP3049；数量或类型不符、实参修饰符错误沿普通参数诊断处理。value 是隐式写入参数，不能通过下标实参命名。

## 求值顺序与更新

先求接收者，再按实参在源码中的顺序依次求下标，最后在写入时求右侧并调用访问器。调用仍按形参顺序传递，具名实参重排不改变源码求值顺序。每个下标只求一次，转换也在该实参的求值位置执行。

简单赋值沿用户 setter 规则处理：Copy 结果保留调用前快照，拥有参数移交后仅允许丢弃结果。对象初始化器中的 `[row: ..., column: ...] = value` 沿相同顺序调用 setter 或 init；完整对象、访问权限、初始化阶段及重复具名成员规则保持，重复索引初始化仍依次调用。

复合赋值、前后置增减和 `??=` 复用已捕获的同一组下标。各下标必须为 Copy 且不是借用值，才能传给 getter 并在需要时再次传给 setter；拥有／借用下标的这些读取后更新报告 SHP3014。读取、简单赋值和初始化可沿普通按值调用消费拥有型下标，不引入隐式复制、引用计数或克隆。

`??=` 仍只在 getter 返回 null 时执行右侧与 setter；所有下标在 getter 前均已按顺序求值，非空分支不会省略下标副作用。getter／setter 的分阶段借用、Copy 旧／新结果快照、拥有结果丢弃和 readonly 接收者限制保持。

## 泛型与借用来源

开放泛型体保存已检查的实参到形参映射，具体化复用该映射。接口声明中的参数名可以与实现不同；具名实参沿接口契约绑定，不能在具体化后改用实现的参数名重新解释。

引用和视图返回继续使用普通调用的来源契约及真实地址。返回值来自借用视图下标时，保存该实参所借用的真实拥有来源，活动视图阻止替换它；临时数组及按值消费的拥有型下标不能成为逃逸引用的来源。具名重排不改变规范来源和寿命。

列表模式继续使用原有单个按值 int getter 的查询契约。多参数或其他类型的索引器不会因有 Length／Count 而被视为合法列表模式形状，包括空模式。

## 实现与边界

HirPropertyTarget 保存按形参排列的下标列表及源码求值顺序；HirCall 复用已有的 ArgumentEvaluationOrder。读取后更新将各 Copy 下标按源码顺序保存到内部局部，再供两个访问器调用使用。HIR 解释器、LIR 和借用来源遍历接入列表表示，复用普通调用、移动、参数清理及优化；不增加目标程序参数数组、包装对象、新 LIR 指令或运行库机制。

索引器重载及同声明访问器配对由 [RFC 0232](0232-indexer-overloads.md) 接续。静态索引器、可选／params／引用形参，以及数组本身的多维或具名下标仍未开放。本 RFC 扩展用户索引器，不改变数组／List／Span 的既有元素访问语法。

示例见 [多参数与具名索引器](../../examples/indexer-arguments/README.md)。本功能不构成总体性能、内存或编译速度验收。
