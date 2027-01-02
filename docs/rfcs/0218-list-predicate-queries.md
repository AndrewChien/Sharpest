# RFC 0218：只读 List 谓词查询

状态：原型。接续[Predicate 与批量删除](0217-list-remove-all.md)，为 Copy 元素提供按条件查找与全称／存在查询，复用已有非空函数指针和共享借用。

## 接口与结果

~~~csharp
bool List<T>.Exists(Predicate<T> match)
bool List<T>.TrueForAll(Predicate<T> match)
int List<T>.FindIndex(Predicate<T> match)
int List<T>.FindIndex(int startIndex, Predicate<T> match)
int List<T>.FindIndex(int startIndex, int count, Predicate<T> match)
~~~

这里的声明用于说明内建接口，不是可直接编译的方法声明。支持对应形参名称的具名实参，以及既有 C# 参数位置规则允许的混合调用。FindIndex 返回第一个匹配元素在原 List 中的绝对下标，无匹配返回 -1；两参数形式搜索从 startIndex 到 Count 的后缀，三参数形式只搜索指定数量。

Exists 遇到第一个 true 返回 true；TrueForAll 遇到第一个 false 返回 false。空搜索区间不调用谓词，FindIndex 返回 -1，Exists 返回 false，TrueForAll 返回 true。只读取 Count 内的有效前缀，跳过备用容量、Clear 后及删除后的无效末槽。查询不修改元素、Count、Capacity 或缓冲区，也不消费接收者。

按原下标递增调用谓词，在结果确定后立即短路。每次按值传入 Copy 元素副本；回调修改 struct 形参不影响原值。支持现有 Copy 标量、枚举、struct／记录、元组、可空值、委托与零大小元素；开放泛型须能证明 Copy，例如 unmanaged 约束。拥有元素不能隐式复制给回调，报告 SHP3057。Predicate 与 Func<T,bool> 的名义区别、非空性及无捕获限制沿 RFC 0217。

## 求值、范围与借用

接收者先求值一次，各实参随后按源码顺序各求值一次，具名重排不改变执行顺序；空集合也执行 match 表达式。全部实参执行后才验证范围，之后才可能调用谓词。startIndex 必须位于 [0,Count]，count 必须位于 [0,Count-startIndex]；允许末尾和中间的零长区间。检查不计算可能溢出的 startIndex+count。非法范围沿现有致命 panic 契约退出70，不调用谓词；不模拟可恢复的 CLR 参数异常。

从参数求值前到查询结束保持来源共享借用，允许 in／ref readonly 接收者及合法的共享别名同时读取。参数表达式不能修改、扩容、清空、移动或释放同一来源；活跃独占元素引用或可写视图也会阻止查询。查询结束后释放本次共享权限，不延长其他借用的寿命。

CollectionsMarshal.AsSpan 先建立可写视图；随后转 ReadOnlySpan 的子视图仍保持父独占借用，不能在子视图最后使用前绕过它从原 List 查询。只读句柄类型本身不等于原来源已恢复共享权限。

形状、名称、数量及 ref/in/out 错误报告 SHP3015；确定赋值、移动、转换和权限冲突沿既有诊断。回调 panic 仍致命终止，不展开栈或恢复执行。此查询不新增闭包捕获、任意拥有元素回调或完整 List API；Find／FindLast／FindLastIndex 的接续契约见 [RFC 0219](0219-list-find-and-reverse-queries.md)，FindAll 独立过滤见 [RFC 0220](0220-list-find-all.md)。

## 实现与成本

HirListPredicateQuery 保存查询种类、正式参数位置与源码求值次序。借用返回分析先遍历接收者，再按源码顺序遍历参数。独立 HIR 解释器保存函数地址并自行检查范围、扫描和短路，不借用原生控制流实现。

Lowering 先共享借用来源并保存参数，复用 LirNewView 建立经验证的只读范围。私有索引满足 0 <= index < 范围长度，使用现有 LirElementAddress 和间接 LirCall；命中后汇合到借用结束块。FindIndex 以 startIndex+相对下标得到合法的原集合下标。只证明编译器内部索引边界，保留用户索引检查。

查询算法自身不新增堆分配、重分配、元素集合或委托包装；回调仍承担自身显式分配与计算成本。最坏扫描 O(n)，另加回调成本，额外存储为固定数量的句柄、游标和当前 Copy 值。不新增 LIR 指令、LLVM helper、集合布局或运行库依赖。

Rust 仍为速度、内存与生成代码质量主对照；上述实现和资源性质不表示已完成 Rust 性能验收，也不能证明所有工作负载快于 GC 实现。本功能只安排有针对性的短验证，固定 Roslyn4.14.0／C#12 执行用于共同 C# 语义差分，具体通过范围和失败原因见[进度](../进度.md)。

示例见 [list-predicate-queries](../../examples/list-predicate-queries/README.md)。相同查询的 Array 静态入口与数组实参借用次序见 [RFC 0282](0282-array-predicate-queries.md)。
