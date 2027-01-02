# RFC 0292：Span 前后缀判断

状态：原型。扩展 [SequenceEqual](0067-scalar-sequence-equal.md)、[IEquatable 序列相等](0267-equatable-sequences.md)及[浮点默认相等](0247-floating-collections.md)，为文本和协议解析提供无中间集合的前后缀判断。

## 接口与相等语义

~~~csharp
ReadOnlySpan<byte> data = [71, 69, 84, 32, 47, 13, 10];
ReadOnlySpan<byte> method = [71, 69, 84, 32];
ReadOnlySpan<byte> newline = [13, 10];
bool starts = data.StartsWith(value: method);
bool ends = data.EndsWith(newline);
~~~

Span<T>／ReadOnlySpan<T>支持StartsWith(value)和EndsWith(value)，返回bool。参数为相同元素类型的ReadOnlySpan，接受既有数组、可写视图、切片和有目标的集合表达式转换；不隐式拓宽整个视图的数值元素类型。具名参数为value，接收者和实参按源码顺序各求值一次；即使结果能由长度决定，也先执行实参表达式。

空value总是匹配；value长度大于来源时返回false。其余情况分别从来源的起点或Length减去value长度处，按原顺序比较整个value窗口，不越过逻辑长度或读取其他来源区间。长度不匹配和空窗口不调用用户Equals；发现首个不同元素后短路。EndsWith只选择尾部窗口，窗口内的比较仍从前向后进行。

元素范围沿已有SequenceEqual：现有整数／char／bool、float／double，以及非借用Copy、名义实现IEquatable<T>的结构体。浮点使用默认值相等，任意NaN彼此相等、正负零相等，不用浮点运算符==或原始位相等替代。用户Equals采用既有逐次完整值快照，接收者和参数的修改不写回来源；其分配、副作用、短路和panic仍可观察，不能因忽略查询结果而删除。

泛型须能证明Copy及相等契约，例如where T:unmanaged,IEquatable<T>；unmanaged本身不赋予用户结构体按字节相等能力。普通用户类型的同名方法和非Span接收者的已有扩展解析保持。静态MemoryExtensions调用、显式方法类型实参、比较器重载、文化／忽略大小写策略和方法组转换不在本契约内。UTF-8 string须先选择AsBytes，UTF-16码元须使用显式char视图，不增加隐式编码转换或规范化。

## 借用与资源

两侧在整个调用及实参求值期间只读借用；允许相同具名视图和重叠只读窗口。bool结果不保留来源借用，调用结束后沿最后使用规则恢复权限。未初始化、已移动、活跃可写引用以及右侧修改／替换左侧来源继续拒绝。

既有保守的父借用规则保持：临时可写Slice／范围视图可能保留独占父借用，因而阻止再从原来源建立另一条视图；这与SequenceEqual一致。需要重叠只读窗口时，先从同一个只读视图切片。本功能不增加一般区间不相交证明，不放宽可写别名规则。

判断本身不分配拥有存储，不创建候选数组、复制文本或修改输入。用户Equals及实参工厂的资源成本仍按实际程序计算；零大小元素若有用户相等实现也不能跳过调用。panic继续致命终止，不新增异常展开或清理保证。

## 实现与验证

每个具体只读Span类型分别缓存一个StartsWith和一个EndsWith私有函数。普通调用先保存两侧视图句柄，函数体复用HirArrayLength、短路HirBinary、HirView和HirSequenceEqual：先验证窗口能容纳，再建立起点／尾部窗口并比较。开放模板只检查签名与约束，具体化才请求实际函数体；可写和只读接收者共享同一具体helper。不新增HIR／LIR指令、运行时对象或泛型字典。

原生比较沿已有SequenceEqual路径：整数／bool按完整表示比较，浮点使用默认值相等helper，用户结构体静态调用Equals并保留效果。只读重叠不附加noalias承诺。函数内联和检查消除交由既有LLVM优化，本契约不以复用memcmp或没有中间分配代替性能验收。

定向检查覆盖空／等长／过长、首尾不匹配、偏移和重叠只读窗口、字节与UTF-16、宽整数、浮点NaN／零、用户相等快照及效果、零大小、泛型、临时来源、求值顺序、权限恢复与拒绝边界；少量Dev／Release原生执行覆盖组合路径和忽略结果仍保留panic。示例见 [span-affixes](../../examples/span-affixes/README.md)，实际短验证及失败记录见[进度](../进度.md)。Rust仍为性能、内存及生成代码质量主对照，本功能不安排长性能校准或全仓回归。
