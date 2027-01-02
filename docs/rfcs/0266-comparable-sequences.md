# RFC 0266：IComparable 元素默认排序与二分查询

状态：原型。扩展 [RFC 0261](0261-binary-search.md) 与 [RFC 0262](0262-scalar-sort.md) 的默认顺序，复用 [RFC 0264](0264-comparer-binary-search.md) 的名义接口解析和静态分派。

## 接口与支持范围

```csharp
struct Row : IComparable<Row>
{
    public int Key, Tag;
    public readonly int CompareTo(Row other) =>
        Key < other.Key ? -1 : Key > other.Key ? 1 : 0;
}

Span<Row> rows = stackalloc Row[]
{
    new() { Key = 7, Tag = 70 },
    new() { Key = 1, Tag = 10 },
    new() { Key = 3, Tag = 30 }
};
rows.Sort();
int found = rows.BinarySearch(comparable: new Row { Key = 3 }); // 1
List<Row> list = new() { new() { Key = 7 }, new() { Key = 1 } };
list.Sort();
int missing = list.BinarySearch(item: new Row { Key = 3 });     // ~1
```

可写 `Span<T>.Sort()` 与 `List<T>.Sort()`，以及 `Span<T>`／`ReadOnlySpan<T>.BinarySearch(comparable)` 和 `List<T>.BinarySearch(item)`，支持名义实现 `System.IComparable<T>` 的非借用 Copy 用户结构体。接口的 T 必须是元素自身类型，实现提供 public 实例方法 `int CompareTo(T other)`，形参和结果均按值传递。普通同名方法、其他命名空间的同名接口和 `IComparable<其他类型>` 不构成该契约。

支持宽结构体、记录、泛型结构体、继承接口以及含可空字段的 Copy 结构体。泛型方法可以使用 `where T : unmanaged, IComparable<T>`；具体化后仍检查实际元素和实现。元素不因默认比较而被额外限制为 unmanaged。内建标量顺序、Comparison 委托与显式 IComparer 重载继续沿各自既有路径；显式比较器可以覆盖元素默认顺序。

排序返回 void，覆盖当前切片或 List 的 Count 前缀，Count／Capacity 不变，搬移完整元素且不保证稳定性。查询要求来源按同一一致顺序排列，不扫描有序性；命中返回视图相对下标，不保证选择哪一个重复项，未命中返回 `~插入点`。单参数具名参数仍是 Span 的 comparable 和 List 的 item。比较只检查结果的负／零／正，不对结果取负，接受 int.MinValue 和 int.MaxValue。

当前不开放 class／拥有／借用元素、可空元素本身的默认顺序、非泛型 IComparable、Span 异构针值、接口值／装箱／动态分派、静态 MemoryExtensions 调用及本 RFC 实例形式的显式方法泛型实参。Array.Sort 的单数组入口另见 [RFC 0275](0275-array-sort.md)。非 Copy／借用元素限制沿 SHP3057；缺少匹配契约或错误形状沿 SHP3045（Span）／SHP3015（List），转换、接口实现、初始化及只读来源沿既有诊断。List.BinarySearch 的后续范围与 null／无类型 default 选择默认顺序见 [RFC 0271](0271-list-binary-search-ranges.md)，List.Sort 的范围与默认顺序见 [RFC 0272](0272-list-sort-ranges.md)。Array.BinarySearch 的静态入口另见 [RFC 0276](0276-array-binary-search.md)，采用与 List 相同的中点快照方向。

## 求值、快照与兼容边界

接收者先求值，针值随后求值，各一次。空查询仍求针值但不调用 CompareTo；空／单元素排序不比较。排序独占来源，查询只读借用来源；实参求值期间仍保护来源，不能借针值求值替换或移动正在查询的 List。查询后的下标不延长借用，来源随后可按原有规则修改或移动。

比较时始终传递完整值快照，CompareTo 不能通过修改接收者或按值形参改变容器和调用者的针值。接收者状态具体为：

| 操作 | 实际比较 | 可变接收者状态 |
| --- | --- | --- |
| Sort() | 左元素快照.CompareTo(右元素快照) | 每次比较重新取得左元素快照 |
| List.BinarySearch(item) | 中点元素快照.CompareTo(针值快照) | 每个中点重新取得元素快照 |
| Span／ReadOnlySpan.BinarySearch(comparable) | 查询局部针值.CompareTo(中点元素快照) | 同次查询共用一个局部针值快照 |

Span 比较方向与 List 相反，直接调整分支判断，避免结果取负溢出。针值实参只求值一次，先保存局部快照；局部针值的修改仅在同次 Span 查询内保留。所有比较结果应描述同一个一致顺序；比较次数和轨迹不属于跨实现兼容契约。

**可变 CompareTo 存在明确迁移差异。** 本机 .NET 默认排序可将某些可变结构体接收者的修改回写元素；Sharpest 固定采用上述快照规则，不复现这种回写。依赖回写、副作用次数或具体比较轨迹的代码需要调整，建议使用只读且顺序一致的 CompareTo。共同 C# 语法检查仅用于共同支持的结果语义；可变快照行为独立按 Sharpest 契约检查。

CompareTo 自身可以分配临时资源、调用其他方法或 panic，效果必须保留，临时资源沿既有规则清理；即使排序输出或查询结果未使用也不能删除这些效果。panic 沿现有失败退出，不实现 CLR 异常包装或排序恢复。

## 编译与资源

接口是内嵌普通源码 `Runtime/Comparable.sp`。源码出现 IComparable 且未提供同全名、同泛型元数声明时注入；名义身份与签名检查复用既有比较接口解析。HIR／LIR 在原操作上记录已选具体 CompareTo 方法，查询另保留针值是否作为接收者，不引入比较器适配对象。

解释器直接调用具体方法，并按上表建立快照位置。LLVM 按具体方法身份复用排序 helper，查询另区分针值／元素接收者身份。排序比较 helper 保存左值局部副本后调用具体方法，继续使用既有插入排序、三数取中有界分区和深度耗尽堆排序回退；只递归较小分区。查询在入口分配一个接收者位置，Span 保存针值一次，List 在每次读取中点后覆盖该位置。

无接口对象、虚表、装箱或比较器适配器，不新增算法堆分配。辅助存储按实际元素大小计：二分查询 O(sizeof(T))，排序 O(sizeof(T) * log n) 栈空间，另计 CompareTo 自身的调用资源。比较次数分别为 O(log n) 和最坏 O(n log n)。聚合搬移保留完整字段，源读写 align 1，不新增 noalias 承诺。用户比较路径不标记 memory(none)、仅参数内存效果或 willreturn；标量路径保留既有效果属性。

这些是实现与复杂度约束，不代表已通过 Rust 性能／内存或相对 GC 速度验收。

连续视图的字典序比较另见 [RFC 0294](0294-sequence-compare.md)：SequenceCompareTo逐次使用左／右元素快照，保留首个非零CompareTo结果，不提供查询局部可变针值或排序写回。

## 验证与示例

短检查覆盖升／降序、完整聚合字段、含可空字段、记录、泛型与继承接口、方法重载、求值顺序、切片／有效前缀、空／单元素／零大小值、借用与初始化拒绝，以及显式比较器覆盖。可变接收者另核对元素和调用者针值不变、查询方向、查询局部状态、实际分配与释放。

原生只运行短组合、未使用结果的比较 panic 和测试专用零深度堆排序回退；后者不扩展正式库 ABI。关联回归只选受影响排序／查询的非原生短项，不运行旧原生矩阵、长性能校准或历史回放。实际批次及失败修正记录见 [进度](../进度.md)，可执行示例见 [comparable-sequences](../../examples/comparable-sequences/README.md)。
