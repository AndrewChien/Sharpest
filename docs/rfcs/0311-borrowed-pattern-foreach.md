# RFC 0311：借用ref struct枚举器与可变Copy状态

状态：已实现借用聚合作为同步foreach来源和枚举器。扩展[只读借用聚合](0059-readonly-ref-structs.md)、[嵌套借用聚合](0151-nested-readonly-borrowed-aggregates.md)及[RFC 0307](0307-pattern-foreach.md)至[RFC 0310](0310-extension-pattern-foreach.md)的枚举模式；对应根设计第6.2节来源与借用规则、第8.3节静态枚举器。

## 固定借用字段与可变状态

除原有readonly ref struct外，允许ref struct声明可变的普通Copy状态，例如游标索引、计数、布尔值、普通Copy子结构或Copy自动属性。仍须至少保存一个ReadOnlySpan或嵌套借用聚合；全部字段继续满足Copy条件，不允许拥有对象／数组／集合或可写Span字段。借用字段必须readonly或仅get自动属性；构造后不能重新绑定借用字段或整体句柄。只读聚合仍要求原有readonly字段规则。

~~~csharp
ref struct Cursor
{
    readonly ReadOnlySpan<int> values;
    int next;
    public Cursor(ReadOnlySpan<int> input) { values = input; next = 0; }
    public bool MoveNext()
    {
        if (next >= values.Length) return false;
        next++;
        return true;
    }
    public readonly ref readonly int Current => ref values[next - 1];
}
~~~

显式构造、全部正常路径初始化、来源输入与整体保守来源集合沿RFC0059／0151。没有default、隐式无参构造、对象初始化或一般句柄重新赋值；仍不开放显式ref/in/out聚合句柄、ref聚合局部／返回、堆容器存储或借用类型泛型实参。副本复制当前Copy状态及借用头，之后可以独立推进，但全部副本继续保护同一组底层来源。readonly成员和只读嵌套字段不能调用可写方法。

## 物理存储与底层来源分开检查

普通可写实例方法使用已有ref this修改真实聚合槽；readonly实例方法使用in this。底层借用字段始终固定且只读，因此修改游标状态不获得写入底层数据的权限，也不能使已有元素引用失效。

降低层分别保存聚合物理头部的调用借用和底层来源的共享调用借用。ref this的两阶段激活、别名冲突与写权限用于头部；底层来源只读。输入聚合的抽象来源使用独立的编译期权限根，避免把参数槽中的索引字段当成底层数据。确定赋值和所有权检查初始化这些根，LLVM不为它们生成存储；没有新增目标运行时字段、对象、借用表或引用计数。

调用结束分别结束两组调用借用。返回视图／元素引用只携带已检查的底层来源，不延长局部游标物理槽的寿命。持有游标Copy字段的ref局部时仍不能重叠调用可写游标方法；较晚实参对同一头部的重叠修改也继续拒绝。按值聚合实参仍在各自求值点复制真实快照，后续参数不能回改已求得的值。

## 同步枚举与生命周期

GetEnumerator可按值返回受支持的ref struct；借用聚合也可提供GetEnumerator实例或按值扩展入口。返回引用句柄仍拒绝；接口来源契约返回具体借用枚举器时必须声明BorrowedFrom。借用类型仍不能作为普通泛型类型实参，但泛型拥有者可包含普通元素参数，受约束来源也可返回具体命名借用枚举器。MoveNext与Current保持原有形状选择和模板保持规则；借用视图／聚合本身作为按值Current元素见[RFC 0312](0312-borrowed-current-foreach.md)。

来源求值一次，临时来源保存到循环退出；GetEnumerator返回借用通过既有来源推断传播。隐式枚举器保存真实Copy状态，每轮调用同一槽的MoveNext。Current按值或ref readonly均可使用；ReadOnlySpan字段不提供可写元素地址。借用聚合不拥有缓冲区，离开循环只结束相关借用，不释放来源对象。

只要下一轮、其他副本或派生结果仍会使用来源，就不能修改、移动、覆盖或释放任一候选来源。来源集合继续保守覆盖整个原拥有者；不会根据实际索引或仅读某字段缩小权限。正常耗尽、continue、break和return沿既有清理；最后一次相关使用结束后来源恢复权限。

从外部输入取得的只读元素引用可以比局部枚举器活得久，只要输入本身仍有效；引用由真实getter指针返回，来源集合仅负责约束寿命。局部拥有数组、按值拥有参数或临时拥有者中的引用不能随返回逃逸；不能通过隐式枚举器绕过原有SHP3010检查。

## 验证与边界

短验证覆盖C#共同值、拥有及借用来源、临时包装、静态与stackalloc来源、空／嵌套／提前退出、Copy状态副本、只读Current、泛型拥有者、接口来源契约、按值扩展入口、底层来源保护、头部别名冲突、局部逃逸与合法外部元素引用返回；相关既有只读和嵌套聚合做定向回归。一个release原生程序核对实际游标状态、原数组及栈数据、循环后写回和跨函数返回的真实元素地址。实际失败、修正及批次见[进度](../进度.md)。

示例见[borrowed-pattern-foreach](../../examples/borrowed-pattern-foreach/README.md)。可写Span字段、拥有成员、一般句柄重绑、接口值／动态IEnumerable、异步、继承查找、ref解构头部与struct释放钩子继续独立推进；不扩大List构造或AddRange来源。没有全仓回归、旧原生矩阵、长性能校准、RSS或Rust计时；静态权限擦除、局部资源计数及功能通过不等于Rust性能、内存或编译速度验收。
