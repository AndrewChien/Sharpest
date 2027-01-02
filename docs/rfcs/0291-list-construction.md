# RFC 0291：List 连续来源构造与对象初始化器

状态：原型。扩展 [集合初始化器](0105-list-initializers.md) 和 [Capacity setter](0290-list-capacity-setter.md)，复用 [集合表达式](0135-collection-expressions.md) 的精确预留与批量复制。

静态用户枚举来源构造另见 [RFC 0315](0315-pattern-list-construction.md)；本RFC的精确长度、Copy复制及一次预留约定适用于原连续来源路径。

## 构造来源与容量

~~~csharp
int[] source = { 1, 7 };
List<int> copy = new(collection: source) { [0] = 3, Capacity = 7 };
List<int> appended = new(copy) { 9 };
// copy 的 Count/Capacity 为2/7；appended 为3/4。
// source 保持1、7，三个集合独立拥有存储。
~~~

构造支持零参数、一个int容量或一个连续来源。接受capacity:及collection:，名称明确选择对应形状；参数只求值一次。容量支持既有隐式int转换，不改变首次分配、负容量终止和后续Add增长规则。

连续来源包括数组、List、Span和ReadOnlySpan，复制其有效长度；List只复制Count前缀，不复制备用容量。返回独立拥有的List，初始Count和Capacity精确等于来源长度；非空正步长结果一次分配和批量复制，无中间拥有数组、逐项Add或结果重分配。空来源不分配结果缓冲区；零大小元素只处理逻辑数量及容量，不调用本机分配器或扫描逻辑元素。

元素须为非借用Copy，源／目标按严格元素身份匹配，包括仅元组项名不同的情况；不隐式拓宽数值元素，不克隆拥有class／struct／string／数组，也不要求默认值。拥有元素和无Copy证明泛型报告SHP3057，类型不符报告SHP1004。来源共享借用只保护复制过程，完成后结果不保留来源借用；允许in／ref readonly、字段、ref返回及临时来源，移动／未初始化／冲突可写借用继续拒绝。

数组和List共同形式以固定工具链C#执行核对。Span／ReadOnlySpan来源作为Sharpest连续存储接口检查，不据此声明完整C#构造重载兼容。直接集合表达式参数使用现有ReadOnlySpan目标规则：可编码常量可用静态只读数据，其他来源沿既有安全栈视图限制，包括unmanaged要求；不新增通用IEnumerable、自定义枚举器或接口装箱。string须显式选择编码视图，不能隐式把UTF-8文本当成char集合。

新增来源形状后，无名且无类型的default／new()不隐式选为容量，报告SHP3054；可用capacity:default或显式int类型。null及collection:default不伪造非空拥有集合，报告SHP3005；显式空视图仍是合法的零长度来源。错误参数数量、名称或ref修饰符报告SHP3015。

## 初始化顺序与权限

构造及复制完整结束后，按源码顺序执行集合初始化器或对象初始化器，最后发布新拥有值。不能把来源长度与后续集合初始化项合并预留：每个元素按原Add增长和消费规则加入。例如复制2项后追加第3项时容量按原规则增长到4；后续元素的表达式可以修改或清空已经复制完成的来源。

对象初始化器支持Capacity的简单赋值，以及`[index] = value`对已有有效元素的设置。构造容量不创建元素，`new List<int>(9) { [0] = 7 }`仍越界；边界使用Count而非Capacity。Capacity使用既有精确setter，不能小于Count；重复Capacity报告SHP1003，Count及未知成员报告SHP3015。索引可重复设置，每次独立求值，沿既有单int下标规则；具名／ref下标、从末尾索引与List范围索引仍遵循原有未开放边界。

每个索引初始化项先求下标、再求右值，各一次，之后才进入setter做范围检查和写入；右值的副作用或失败不能被过早范围检查跳过。新集合不暴露给用户表达式，原有集合和构造实参的值快照、移动、借用及作用域规则保持。对象成员设置和集合元素添加不混写，不增加嵌套List成员初始化或用户集合Add重载解析。

新集合在初始化完成前保持私有拥有值；正常移动、丢弃、返回和提前结束沿既有清理规则，只释放当前有效前缀与缓冲区一次。panic及OOM仍致命终止，不提供异常展开或原子回滚。

## 实现与验证

将List构造绑定集中在Frontend.ListConstruction。连续复制使用现有HirCollection及只读视图，初始化操作使用HirObjectInitialization、HirListAdd和Capacity属性写入，不新增HIR／LIR指令、List布局或运行时。下标初始化按List类型缓存私有setter签名与具体函数体，普通调用先保存全部实参，再在函数体内执行既有HirAssign；它与Capacity访问器共用私有函数体队列。开放泛型检查签名和权限，具体化才请求实际函数体。

定向检查覆盖独立性、精确容量、初始化顺序、复制后来源权限恢复、旧Add增长、完整Copy表示、无默认值元素、零大小、具名参数、泛型、临时／ref来源及拒绝边界。少量Dev／Release原生执行覆盖组合路径和非法容量。示例见 [list-construction](../../examples/list-construction/README.md)，实际短验证与范围见[进度](../进度.md)。

Rust仍为性能、内存及生成代码质量主对照；精确预留、批量复制及短功能检查不替代总体性能、RSS、编译速度或相对GC速度验收。本功能验证不安排长性能校准、全仓回归或历史回放。
