# RFC 0058：普通 struct 的显式构造与只读成员

状态：原型。为原始 CsvRow 所需的初始化与只读表面语法提供基础；本 RFC 不开放 ref struct 或借用字段。运行性能和内存仍以 Rust 为主对照。

## 表面语法与布局

普通 struct 可声明多个显式实例构造函数，按 [RFC 0154](0154-constructor-overload-shapes.md) 收集候选，已有类型转换排序由 [RFC 0155](0155-constructor-overload-conversions.md) 扩展，支持语句体、表达式体、public/internal/private 与按值／in／ref／out 参数；引用模式与输出契约见 [RFC 0153](0153-constructor-reference-parameters.md)，具名实参和受限默认值由 [RFC 0092](0092-constructor-arguments.md) 扩展。显式无参数构造必须为 public。构造可以使用普通分支、循环、局部值、调用、this 赋值和无表达式的 return。class 显式构造由 [RFC 0096](0096-class-constructors.md) 接续。同类型 this 构造链见 [RFC 0157](0157-this-constructor-chains.md)。不支持完整上下文重载推断、base 构造链、记录显式构造、主构造、构造属性及 in/ref/out 之外的参数修饰符。

支持 readonly struct、readonly 字段、仅有 get 的实例自动属性，以及普通 struct 的 readonly 实例方法。readonly struct 的实例字段必须声明 readonly，全部实例方法和 getter 使用 in this。自动属性保存为按源码声明顺序排列的字段；不增加对象头、隐藏堆对象、共享计数或虚分派。Copy 和默认值能力仍由所有字段递归决定。

普通属性/索引器的表达式或显式 getter 规则保留。仅 get 自动属性支持普通 struct 中无初始值、无属性标注、无访问器修饰符的按值形式；class 自动属性见后续 [RFC 0097](0097-class-auto-properties.md)。可写自动属性及 setter 访问修饰符由 [RFC 0098](0098-auto-property-setters.md) 扩展；init、静态自动属性和借用字段尚未开放。

## 初始化与执行顺序

显式 new 在参数表达式按源码顺序求值后执行构造函数，然后按顺序求值和安装对象初始化器。构造函数内可对本次 this 的直接 readonly 字段和自动属性赋值、复合赋值或增减；不能藉此修改其他实例或取得属性的可写引用。初始化器接受可写字段及后续 RFC 0098 的可访问 setter。构造后的 readonly/仅 get 成员不能由初始化器覆盖，区别于位置记录的 init 属性。

当前构造写入权限识别 Name 与 this.Name 的直接语法目标；括号包裹的只读目标和嵌套只读负载的写入暂未开放。

可默认初始化的存储在构造入口取得 Sharpest 逻辑默认值；包含无默认值拥有字段的聚合递归初始化可默认子字段，其余叶位置保留未初始化状态。现有 CFG 确定赋值与所有权分析要求每条正常返回路径提供完整有效的 this；读取未初始化拥有位置、移动后未恢复就返回均拒绝。不用空指针冒充已初始化唯一拥有者。

new S() 在有显式无参数构造时执行该构造；只有带参构造时仍可使用隐式零参数默认构造，但所有字段必须有有效默认值。default(S)、default 与数组元素的默认初始化始终使用默认值，不能执行用户无参数构造。Sharpest string 的默认值为空 UTF-8 字符串，C# string 的默认值为 null；此差异沿用已有文本契约。

实现将构造体绑定为返回该 struct 的内部函数，this 是局部位置，不是调用者传入的第二个拥有者。沿用部分初始化、正常返回移动与确定性清理；构造没有隐式装箱、GC 或引用计数。逻辑默认写入可被优化器消除，但不得改变初始化或资源语义。当前 panic 终止而不展开；本 RFC 不承诺异常构造恢复或 OOM 恢复。

## 只读与资源

Copy 自动属性读取返回快照，不能作为显式 in/ref/out、ref 局部或 ref 返回目标。readonly 字段仍可提供 ref readonly 位置。拥有自动属性及拥有 readonly 字段仅提供共享读取，不能隐式复制/移动或修改其可达负载。此规则比 C# 引用类型字段的浅 readonly 更严格；需要可写共享对象时须另行设计明确的共享机制。

只读成员中的拥有来源仍受借用分析保护：视图不能逃离临时拥有者，来源不能在视图最后使用前被覆盖、移动或释放。构造函数的直接赋值权限只用于当前 this 的目标，不放宽 ref/out 参数、其他实例或嵌套负载的写权限。

## 迁移与验收边界

原始 TinyCsvParser.CsvRow 的 readonly ref struct、两项 ReadOnlySpan 字段、借用聚合的来源传递与返回/存活规则另见 [RFC 0059](0059-readonly-ref-structs.md)。GetString/反转义还涉及 UTF-16 拥有文本与原始 .NET 字符串语义。不能把只含位置数字的示例称为完整原始 CsvRow 迁移。

验证应覆盖同源码 C# / HIR / native O0/O2、非法构造与只读访问、提前返回/部分初始化、构造与初始化器顺序、手写真实资源轨迹，以及 Rust 的实际产物。静态消除和代码大小不替代计时、完整进程内存、GC 对照或编译速度验收。
