# RFC 0272：List.Sort 范围排序

状态：原型。扩展 [标量排序](0262-scalar-sort.md)、[IComparer 排序](0265-comparer-sort.md) 和 [IComparable 元素](0266-comparable-sequences.md)，与 [List 范围二分查询](0271-list-binary-search-ranges.md) 组合使用。

## 接口与边界

```csharp
list.Sort(index, count, comparer);
list.Sort(index: 1, count: 3, comparer: null);
list.Sort(1, 3, default);
```

仅排序半开区间 [index, index + count)，返回 void。要求 0 <= index <= Count、0 <= count <= Count-index；空 List 同样校验，index=Count、count=0 合法。零／单元素窗口不调用比较方法，但仍求值全部显式实参并校验范围。非法范围沿现有致命 panic，不实现 CLR 异常包装或恢复。

形参名依次为 index、count、comparer，全部按值传入，支持既有具名参数重排和目标类型转换。C# List 没有省略 comparer 的双参数范围形式，也没有接收 Comparison<T> 的范围重载，这两种形状继续拒绝。完整列表的 Sort()／Sort(comparison)／Sort(comparer) 与 Span 原有接口保持。

范围排序保留 Count、Capacity、缓冲区以及完整元素和出现次数。窗口外的有效元素不参与比较或写入，备用容量和删除／Clear 后的旧值不参与排序。排序不稳定，相等元素的相对顺序不作保证。查询可用相同窗口和顺序调用 BinarySearch(index, count, item, comparer)。

## 比较与默认顺序

comparer 为名义实现 System.Collections.Generic.IComparer<T> 的非借用 Copy 结构体，元素须为非借用 Copy 值。泛型、继承接口、聚合／可空和零大小值沿 RFC 0265；比较器每次排序只保存一份私有状态，在插入、分区、递归和堆排序回退中共享，不写回调用者。元素按完整快照传入，比较实参的修改不回写来源。

三参数范围形式的 null 或无类型 default 字面量（含括号）选择默认顺序；default(ConcreteComparer) 仍使用该具体结构体。默认顺序支持现有整数、char、bool、float／double、[按底层整数比较的枚举](0277-enum-default-order.md) 和名义 IComparable<T> 的非借用 Copy 用户结构体。unmanaged 开放模板沿已有 Sort() 规则保存操作，具体化时重新检查实际默认顺序；unmanaged 本身不使任意结构体自动可比较。

浮点 NaN 排在所有非 NaN 前面、NaN 彼此相等、正负零相等；搬移保留原始 NaN／零位模式。用户 CompareTo 使用左元素的新快照调用，保留完整负载、不回写容器；可变状态的迁移差异沿 RFC 0266。比较方法的分配、调用和 panic 效果保留；不承诺与 .NET 相同的比较轨迹。负／零／正判断覆盖整个 int 值域，不通过取负处理顺序。

不新增一般接口值、装箱、class／拥有／借用比较器、拥有／借用元素按值比较、可空元素本身的默认顺序、Comparer<T>.Default／Create、Array.Sort 或静态 MemoryExtensions 调用。范围入口的默认字面量选择不扩大单参数 Sort 的默认比较器规则，不把 null 变成可空函数指针。

## 求值、独占访问与诊断

接收者先求值，所有显式实参按源码顺序各求值并保存一次，然后验证范围、执行排序。具名参数重排不改变执行顺序，较早参数的快照不被后续实参修改。非法范围、零／单元素和未使用排序输出均不能跳过已有实参效果。

List 在全部实参求值期间建立两阶段独占预留，允许读取 Count、短暂 in 查询等共享读取；不能修改、替换、消费、移动或释放来源。实参完成后激活独占权限并排序，结束后恢复原有权限。活跃元素引用、共享视图及冲突可写视图均阻止调用，空窗口也不放宽权限。只读 in／ref readonly 来源不能排序；拥有字段、ref 返回位置及临时集合沿既有求值与清理规则。

错误参数形状、错误名称或缺少名义比较契约沿 SHP3015，非 Copy／借用元素或比较器沿 SHP3057，只读 List 沿 SHP3006；类型转换、确定赋值、移动与借用冲突使用现有诊断。

## 编译与资源

HirSort 增加可选 Index／Count 和范围实参源码顺序，BorrowReturns 遍历新增表达式。前端复用名义 IComparer／IComparable 解析。List Lowering 保留已有两阶段借用，在保存参数后用 LirNewView 校验并建立可写范围头，再执行原有 LirSpanSort；没有新增排序操作种类、LLVM helper 实现或运行时对象布局。

解释器把窗口起点叠加到已有实际存储偏移，以 count 作为排序长度；原生通过范围头的数据指针与长度复用原有排序 helper。继续使用小区间插入排序、三数取中有界分区、只递归较小分区和深度耗尽堆排序回退。算法本身不创建结果容器、来源副本或堆分配，比较器自己的资源成本另计。

窗口长度为 k 时，最坏 O(k log(k+1)) 次比较、O(log(k+1)) 递归深度，另计实际元素／比较器快照的栈存储与用户比较方法资源。不以线性退化算法或临时数组替代现有排序。正确性与资源检查不构成 Rust 性能／内存或相对 GC 速度验收。

## 验证范围

只运行与改动直接相关的短检查：已有标量、NaN／符号零、少量16项阈值附近的非零起点窗口、完整元素与窗口外保持、具名顺序和参数快照、空／末端／非法范围、有效前缀、泛型与继承接口、只读／初始化拒绝、两阶段共享读取、移动和活跃借用冲突，以及用户状态、快照和资源效果。

原生仅一个新功能短组合、少量无后续读取仍保留 panic 的用例和一个受影响旧比较器短组合；不重复完整守卫页、原生配置矩阵、强制堆排序回退、完整回归、长性能校准或历史回放。可执行输入见 [list-sort-ranges](../../examples/list-sort-ranges/README.md)，实际批次与测试修正见 [进度](../进度.md)。Rust 仍是性能、内存和生成代码质量的主对照，.NET 仅补充共同语义核对。
