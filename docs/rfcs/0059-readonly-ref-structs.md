# RFC 0059：只读借用聚合

状态：原型。可变Copy状态及借用枚举扩展见[RFC 0311](0311-borrowed-pattern-foreach.md)，本RFC保留只读子集契约。提供原始 TinyCsvParser.CsvRow 所需的 readonly ref struct、视图字段及来源传递基础。性能、内存和生成代码继续以 Rust 为主对照；实际 CsvRow 的文本与反转义适配见 [RFC 0061](0061-csv-row-owned-text.md)，原始 C# 接口仍有显式所有权差异。

## 类型与表面语法

支持 readonly ref struct，至少包含一个 ReadOnlySpan<T> 或嵌套只读借用聚合字段，也可使用仅 get 自动属性。其他成员必须是普通 Copy 值。字段声明须 readonly；不支持 Span<T> 字段或拥有型字段。嵌套类型、整体安装与构造初始化边界见 [RFC 0151](0151-nested-readonly-borrowed-aggregates.md)，现有元素类型规则仍适用。

```csharp
readonly ref struct Row
{
    readonly ReadOnlySpan<char> line;
    readonly ReadOnlySpan<int> starts;
    public int RecordIndex { get; }
    public Row(ReadOnlySpan<char> line, ReadOnlySpan<int> starts, int index)
    {
        this.line = line;
        this.starts = starts;
        RecordIndex = index;
    }
    public int Count => starts.Length;
    public ReadOnlySpan<char> GetSpan(int index) => line.Slice(starts[index], 1);
}
```

这是借用语义，不是第二份所有权。聚合为 Copy 值，可以复制、按值传参/返回及使用实例方法、getter 和现有 int 索引器。隐式实例接收者仍为 in this。运行期只保存声明的字段和目标 ABI 填充；来源、loan 和生命周期没有运行期表示，不增加对象头、隐藏堆对象或引用计数。

借用聚合不能存储在普通 struct、class、记录、数组、List、迭代器、Span 元素、Option/Result 或可空值内。类型限制也检查未调用的方法。没有 default、隐式零参数构造、对象初始化器；局部必须在声明处初始化。聚合句柄重新赋值、显式 in/ref/out 聚合参数、ref 聚合局部/返回和条件 ref 聚合仍拒绝。实例接收者是内部已验证的例外。

## 构造、来源与确定赋值

沿用 RFC 0058 的显式构造，多个构造按 [RFC 0154](0154-constructor-overload-shapes.md) 收集候选，并按 [RFC 0155](0155-constructor-overload-conversions.md) 比较已有类型转换，具名／可选实参见 RFC 0092，in/ref/out 见 [RFC 0153](0153-constructor-reference-parameters.md)。构造函数至少需要一个按值视图／借用聚合或 in/ref 输入；普通按值拥有参数和 out 参数可用于计算，但不能成为返回借用字段的存储来源。构造可以有分支、循环和裸 return。

只读视图字段只允许通过当前 this 的直接 Name 或 this.Name 目标，在独立的简单赋值语句中初始化；构造期间可重复安装来源。每次安装都必须能证明来自构造函数的借用输入或 RFC 0060 的独立静态空视图，可经过局部别名、切片、其他借用聚合字段或有锚点的调用/条件来源。任一候选依赖局部拥有存储、按值拥有参数或临时拥有者，均拒绝，不能通过另一条合法分支掩盖。

普通 Copy 子字段在入口初始化，视图和嵌套借用字段保持未初始化；不为预写内部标量而读取未初始化的嵌套句柄，嵌套字段由自己的构造结果整体安装。现有 CFG 确定赋值检查要求所有正常返回路径提供完整聚合。构造目标写入直接访问物理 this；观察聚合，包括通过它读取字段，要求整个聚合已初始化。因此会保守拒绝部分只读取已初始化字段、但其余借用字段尚未完成的构造。panic 仍为终止，不承诺异常展开或可恢复 OOM。

编译器用构造接收者的符号身份识别隐藏 this，不能根据标识符文本把用户的 @this 局部当作构造结果。

## 保守的整体来源集合

首个子集不分别推断每个借用字段的最小生命周期。聚合在编译期关联一个完整来源集合：构造结果保守包含全部未被 scoped 限定的按值视图／借用聚合及 in/ref 实参的来源（scoped 字段检查见 [RFC 0258](0258-scoped-parameters.md)），即使某个实参未实际存入字段；读取任一视图字段继续携带整个集合。聚合的普通观察也保持这组来源有效。

真实聚合存储、真实视图指针/长度与来源集合分别表示。字段读取从实际 struct 槽加载视图头，借用权限应用于底层拥有者集合，不能用结构体槽地址冒充切片数据地址。复制和借用返回传播这些来源，不能把副本的局部存储误作被引用数据的寿命根。

整个源码内的函数来源契约延续固定点推断。按值视图/聚合参数作为借用输入；视图字段返回映射到聚合输入的来源集合，不在拥有者路径后误追加聚合字段。仅 get 自动属性的 Copy 快照保留来源。返回 scalar 字段的地址、返回聚合句柄的引用以及现有未开放的元素地址返回形式均不在此子集中。

调用时为全部来源建立共享权限。每个按值聚合实参在自己的求值点复制实际字段值，后续实参即使在构造期间修改 this 的普通字段，也不能改变早先实参的快照；隐式 in 接收者继续引用真实槽。返回值保留调用契约指定输入的完整集合。条件聚合只求值选中的分支，权限合并所有候选，并保留每个祖先 loan；有锚点的转发/递归沿用现有规则，超过 64 个返回候选仍报错，不截断安全约束。switch 表达式的聚合结果按 [RFC 0148](0148-switch-borrowed-results.md) 合并全部候选来源。

沿用 CFG 非词法生命周期。任一副本、派生视图或调用结果仍将使用时，不能移动、覆盖、释放或修改任一来源；全部相关借用最后使用后恢复权限。区间仍保守覆盖整个底层拥有者，不能证明不同索引/字段来源相关性。这会拒绝部分 C# 允许、或更精细 Rust 生命周期可表达的程序；编译器不通过克隆、共享计数或切换内存管理策略绕过诊断。

## 迁移与验收边界

原始 CsvRow 的两个 ReadOnlySpan 字段、Copy options、记录位置自动属性和构造形状可以用本契约表达。示例和基准只验证这种借用聚合及切片返回；空视图和范围表达式见 RFC 0060；原始 GetSpan 从拥有字符串返回视图的语义，以及 GetString 的 .NET UTF-16 字符串 API、stackalloc，不能直接照搬；显式 scratch 与拥有结果的行接口见 RFC 0061。不能把借用聚合探针或该适配接口称为完整原库迁移。

验收覆盖同源码 C#/HIR/native O0/O2、不同底层拥有者、复制/传参/返回、构造分支、递归、条件来源、只读自动属性快照、来源失效拒绝、最后使用后恢复、真实分配/释放轨迹，以及实际 Rust DLL 的输出、堆请求和代码。代码体积与静态消除不替代计时、完整进程内存、GC 主张、编译速度、多平台或借用检查器独立安全评审。
