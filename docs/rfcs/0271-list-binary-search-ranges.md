# RFC 0271：List.BinarySearch 范围与默认比较器

状态：原型。扩展 [默认顺序二分搜索](0261-binary-search.md)、[结构体 IComparer](0264-comparer-binary-search.md) 和 [IComparable 元素](0266-comparable-sequences.md)，补齐有序列表的范围查询。数组静态入口另见 [RFC 0276](0276-array-binary-search.md)。

## 接口与结果

```csharp
int found = list.BinarySearch(index, count, item, comparer);
int defaultOrder = list.BinarySearch(index, count, item, null);
int wholeList = list.BinarySearch(item, default);
```

四参数形式查询半开区间 [index, index + count)，命中返回元素在完整 List 中的绝对下标；重复值不保证返回首项。未命中返回绝对插入点的按位取反，调用者以 ~result 还原插入点。合法空窗口返回 ~index，包含 index=Count、count=0 的末端窗口。

形参名依次为 index、count、item、comparer，全部按值传递。支持具名参数重排和既有目标类型转换。C# List 没有省略 comparer 的三参数范围形式，该形状仍拒绝。范围要求 0 <= index <= Count、0 <= count <= Count-index；空 List 也校验，负数、溢出式大计数和越界沿致命 panic。计数用剩余长度验证，不用 index+count 的溢出结果判断是否合法。

## 比较契约

comparer 为名义实现 System.Collections.Generic.IComparer<T> 的非借用 Copy 结构体时，沿 RFC 0264 静态分派；每次查询保存一份独立比较器状态，后续 Compare 调用在该状态上累积，调用者比较器不被回写。支持现有 Copy 聚合、可空、泛型及继承接口，不要求元素自身实现 IComparable。

List 的双参数和四参数形式均允许 null 字面量或无类型 default 字面量（包括括号）选择默认顺序。这是编译时选择，不产生接口值、可空比较器或运行时默认比较器对象。default(ConcreteComparer) 仍按该具体结构体比较器处理；不开放一般接口值、条件比较器或 Comparer<T>.Default／Create。Span 的比较器重载保持原有具体类型要求，不能用 null／无类型 default 选择默认顺序。

默认顺序支持现有整数、char、bool、float／double、[按底层整数比较的枚举](0277-enum-default-order.md)，以及名义实现 IComparable<T> 的非借用 Copy 用户结构体。浮点 NaN 排在所有非 NaN 前面、NaN 彼此相等、正负零相等。用户结构体沿 List 的“中点元素新快照.CompareTo(针值新快照)”规则，每次比较重新建立完整接收者，不回写来源或调用者针值；具体可变状态迁移差异见 RFC 0266。可空元素本身的默认顺序、class／拥有／借用元素仍未开放。

仅要求指定窗口按所选顺序排列，窗口外元素及备用容量不参与查询。算法不扫描或修复有序性，不保证不一致比较器的结果。自定义比较只看返回值的负／零／正，接受 int.MinValue／int.MaxValue。用户方法的分配、调用和 panic 效果保留，不承诺与 .NET 相同的比较轨迹。

## 求值与借用

接收者先求值，所有显式实参按源码顺序各求值并保存一次，然后验证范围、执行比较。参数重排不能改变求值顺序或较早值的快照。非法范围、空来源、零窗口、首项命中和未使用结果均不跳过已提供的实参效果；null／无类型 default 本身没有运行时效果。

只读来源借用覆盖全部实参、校验与比较。参数中不能修改、移动、消费、替换或释放来源，活跃可写视图仍阻止空窗口查询。支持 in／ref readonly、拥有字段、ref 返回位置和临时集合接收者；结果 int 不保留来源借用，调用后恢复原有权限。查询不改变 Count、Capacity 或元素，临时集合按既有完整表达式规则释放。

参数形状和缺失比较契约沿 SHP3015，非 Copy／借用值沿 SHP3057，类型转换、确定赋值及来源冲突沿现有诊断。未使用结果不能消除必要范围检查或用户比较效果。

## 编译与资源

HirBinarySearch 增加可选 Index／Count 和范围实参源码顺序；原单参数及 Span 路径保持。BorrowReturns 遍历新增表达式。范围 Lowering 在实参求值后以已有 LirNewView 建立只读窗口，复用 LirBinarySearch 与现有 LLVM helper。命中结果加 index，未命中的取反结果减 index，从而恢复绝对插入点；在已验证范围内两者均不会超出 int。

解释器也先完成参数与校验，然后在绝对 low／high 窗口中执行同一有界二分查询。原生读取只在选定窗口内，不反转、排序或复制来源，不增加新的 LIR 搜索种类、LLVM helper 实现或运行时对象布局。

算法执行 O(log(count+1)) 次比较，查询自身不新增堆分配。标量辅助存储 O(1)，用户元素和比较器快照另按实际 sizeof(T) 与 sizeof(C) 计入；接收者构造、显式实参和用户回调的分配单独计数。查询资源约束不等于已完成 Rust 性能／内存或相对 GC 速度验收。

## 验证范围

仅运行直接相关短检查：各标量位宽、NaN／符号零、窗口外元素、绝对命中与取反插入点、空／末端窗口、无效范围及 int 极值、具名顺序与参数快照、有效前缀、用户完整快照与比较器状态、泛型／继承接口、初始化与借用拒绝。

原生仅一个新功能短组合、少量未使用结果仍 panic 的用例及一个受共用 Lowering 影响的已有比较器短组合；不重复完整守卫页、旧原生配置矩阵、完整回归、长性能校准或历史回放。可执行输入见 [list-binary-search-ranges](../../examples/list-binary-search-ranges/README.md)，实际批次与失败修正见 [进度](../进度.md)。Rust 仍是性能、内存和生成代码质量的主对照，.NET 仅用于共同语义核对。
