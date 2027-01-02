# RFC 0293：Span 连续子序列搜索

状态：原型。扩展 [IndexOf](0089-index-of.md)和 [LastIndexOf](0268-reverse-sequence-search.md)，复用 [SequenceEqual](0067-scalar-sequence-equal.md)及[IEquatable 快照](0267-equatable-sequences.md)契约。

## 接口与重载

~~~csharp
ReadOnlySpan<int> data = [1, 2, 1, 2, 1];
ReadOnlySpan<int> value = [1, 2, 1];
int first = data.IndexOf(value);          // 0
int last = data.LastIndexOf(value: value); // 2，允许重叠匹配
~~~

Span<T>／ReadOnlySpan<T>的IndexOf和LastIndexOf接收单个同元素ReadOnlySpan，返回当前来源视图内首个／末个完整连续匹配的起点；未命中或value过长返回-1。空value的IndexOf为0，LastIndexOf为来源Length，双方为空时均为0。不是候选元素集合搜索，不改变IndexOfAny／LastIndexOfAny的含义。

参数名为value，接受已有数组、可写视图和有目标的集合表达式转换；条件／switch结果中的直接集合表达式分支保留同一只读视图目标，不隐式拓宽整个序列的元素类型。List需先显式取得视图，UTF-8 string及UTF-16须显式选择编码视图；不增加通用枚举或隐式文本转换。接收者和实参按源码顺序各求值一次，即使空来源、空value或value过长也不跳过实参表达式。

单元素IndexOf／LastIndexOf继续可用，Contains仍为单元素接口。普通有类型表达式按其元素／序列类型绑定，保留既有标量转换；无显式类型的default和new()不能再隐式选择元素，报告SHP3054，可改成default(int)或显式ReadOnlySpan空值。固定C#工具链对这两种无类型形式同样报告重载歧义。显式方法类型实参、静态MemoryExtensions、比较器重载与方法组转换继续不在本原型范围。

元素范围沿已有视图默认相等：整数／char／bool、float／double和名义实现IEquatable<T>的非借用Copy结构体。泛型须证明Copy和相等契约，unmanaged本身不赋予用户结构体按字节相等能力。浮点任意NaN彼此相等、正负零相等；不以浮点运算符==或原始位比较替代。

## 匹配顺序、借用与资源

只搜索可以容纳完整value的候选起点。正向从小到大、反向从大到小寻找与value首元素相等的起点，再从前向后比较剩余窗口，首个差异即结束该候选。长度为1时只执行单元素搜索；空value或value过长不调用用户Equals。匹配起点每次至少推进或缩短一项，重叠匹配不会遗漏。

用户Equals沿Sharpest既有契约逐次获得完整值快照，不把接收者或参数修改写回来源，也不把修改后的临时比较值复用于下一次比较。其分配及panic保持可观察，忽略返回值不能删除可能失败的比较。固定.NET参考对可变Equals状态可能复用比较值；定向夹具已观察到参考程序除零而Sharpest使用新快照正常返回。此类有状态相等的行为按Sharpest快照契约验证，不声称与该参考的全部内部调用行为一致。

两侧在整个调用与实参求值期间共享借用，返回int不保存来源借用，最后使用后恢复权限。相同具名视图及重叠只读窗口合法；移动、未初始化、活跃可写引用及右侧替换来源继续拒绝。临时可写Slice的独占父借用规则与SequenceEqual保持，可从同一只读视图建立需要重叠的窗口。

搜索本身不分配候选数组、前缀表或拥有结果，不修改输入；零大小元素有用户相等时仍保留调用。用户实参工厂及Equals的分配照常计算，panic仍致命终止，不新增异常展开。

## 实现、复杂度与验证

Frontend.SpanSequenceSearch按具体只读Span类型和方向缓存私有函数；开放模板只创建签名，具体化才请求函数体。已有单值搜索绑定在确认实参类型后选择元素或子序列路径，Array.IndexOf／LastIndexOf门面的可信内部单值路径保持。

生成函数使用现有HIR长度、分支、循环、只读视图、HirIndexOfAny和HirSequenceEqual，不新增HIR／LIR指令或运行时对象。先排除空／过长，再将候选范围限制为[0,来源长度-value长度+1)，利用现有单值搜索跳过首元素不符的位置，再比较尾部窗口。长度、位置增减均受候选范围保护；反向用剩余前缀长度收缩，避免零位置减一或越界读取。

额外搜索存储为常量大小；候选扫描复用已有标量／向量路径。重复首元素和长公共前缀下，尾部验证可能使最坏时间达到O(N×M)，不保证线性时间。后续须以Rust主对照评估周期输入、长模式和实际解析负载，决定是否引入不同的搜索算法；当前功能短验证不代表性能门槛已完成，不安排长校准。

短检查覆盖首末完整匹配、重叠、尾部不完整候选、偏移、空／过长、单元素重载、不同表示、默认浮点相等、用户快照／效果、泛型、参数顺序、权限恢复及拒绝边界；少量Dev／Release原生执行覆盖组合路径和忽略结果仍保留尾部比较panic。可运行示例见 [span-sequence-search](../../examples/span-sequence-search/README.md)，实际报告和失败记录见[进度](../进度.md)。
