# RFC 0265：结构体 IComparer 原地排序

状态：原型。扩展 [RFC 0263](0263-comparison-sort.md) 的排序重载，复用 [RFC 0264](0264-comparer-binary-search.md) 的名义比较契约与静态分派。

## 接口与重载

```csharp
struct Descending : IComparer<int>
{
    public readonly int Compare(int x, int y) => x > y ? -1 : x < y ? 1 : 0;
}

Span<int> keys = stackalloc int[] { 1, 7, 3 };
Descending order = default;
keys.Sort(comparer: order);
int index = keys.BinarySearch(value: 3, comparer: order); // 1
List<int> list = new(8) { 1, 7, 3 };
list.Sort(order);
```

新增可写 `Span<T>.Sort(comparer)` 与 `List<T>.Sort(comparer)`，返回 void。比较器名义实现 `System.Collections.Generic.IComparer<T>`，提供 `public int Compare(T x, T y)` 实例方法；比较器和元素均须为非借用 Copy 值。支持实例字段、可变／只读 Compare、泛型结构体、继承接口与 unmanaged 接口约束，元素包括已有标量、枚举、Copy 结构体／宽结构体／记录／元组／可空及零大小值。普通同名方法不构成比较契约。

保留 `Sort()` 默认标量顺序与 `Sort(comparison)` 无捕获委托路径；IComparable<T> 用户元素的默认顺序另见 [RFC 0266](0266-comparable-sequences.md)。具名 `comparer:` 选择名义接口路径，具名 `comparison:` 选择 `Comparison<T>`；位置实参优先使用自身的匹配名义比较契约，否则沿既有委托目标类型与转换规则。lambda／方法组仍按 Comparison 绑定；条件／switch 比较器优先保留自然类型，不能只因包含 default 分支便强制按委托绑定。带用户隐式转换的具体比较器，位置实参保留其匹配接口身份，显式 `comparison:` 则使用已有转换规则。

复用二分查询的接口解析，避免各 API 独立进行签名或鸭子类型判断。错误参数形状或具名 comparer 缺少名义契约报告 SHP3015（List）／SHP3045（Span）；非 Copy／借用值报告 SHP3057；只读来源、初始化、接口实现和转换错误沿既有诊断。

本原型不开放接口值／装箱／动态分派、class／拥有型比较器、借用比较器、拥有／借用元素按值比较、泛型方差、Array.Sort／静态 MemoryExtensions 调用、显式方法泛型实参或 Comparer<T>.Default／Create。List 三参数范围排序及其 null／无类型 default 默认顺序选择另见 [RFC 0272](0272-list-sort-ranges.md)。单参数重载保持原有具体比较器／委托规则，默认排序使用无参数形式。不同具体比较器类型之间的条件公共接口转换仍受既有接口值限制。

## 求值、状态与所有权

接收者先求值，再求一个比较器实参，各执行一次。空／单元素仍求比较器实参但不回调。比较器按值保存独立快照，可变 Compare 在该快照上累积状态，不回写调用者；插入排序、分区、递归及堆排序回退共享同一份状态，不能在 helper 边界重新复制或重置。

两个元素实参均为完整值快照，修改形参不修改容器。比较器返回负／零／正数描述顺序，不作结果取负，接受整个 int 值域。调用者负责提供一致顺序；比较次数、调用次序和相等项的相对位置不作兼容承诺。排序原地覆盖当前切片或 List 的 Count 前缀，Count／Capacity 不变，保留完整元素及其出现次数。

继续使用既有来源借用保护：List 在实参求值期间建立两阶段独占预留，允许共享读取 Count，拒绝移动、替换或可写修改来源，激活后才排序。Span 沿可写视图 loan 保护底层位置，活跃冲突借用及只读来源拒绝；返回后不延长借用。比较器自身不能通过 Copy 状态携带被禁止的拥有／借用来源。

比较器可以分配临时值、调用其他函数或 panic，这些效果执行并沿现有规则清理；即使排序结果未被使用也不能删除回调效果。panic 沿现有失败退出，不实现 CLR 异常包装或排序恢复。

## 实现与资源

`HirSort`／`LirSpanSort` 保留既有比较器值表达式／Operand，增加可选具体 Compare 方法。比较器仍进入 Inputs 和 BorrowReturns 遍历，来源继续按真实写入 Place 处理。Lowering 保持原有求值与来源预留顺序。

解释器在一次排序中建立一个独立比较器状态位置，直接调用具体 Compare。LLVM 复用既有 introsort 模板，按实际 Compare 方法身份生成 helper。排序入口接收比较器完整值，在入口块保存一次栈位置；全部内部 helper 传递该位置指针，比较 helper 直接调用具体方法，无接口对象、虚表或装箱。入口块局部存储随调用返回释放，不在排序循环中反复动态分配状态。

默认和委托路径保留各自现有比较身份及调用方式；bool 存储 i8 与方法实参 i1 转换、聚合值搬移和 align 1 保持。自定义路径不附加 `memory(none)`、`memory(argmem: readwrite)` 或 `willreturn` 等过强效果承诺，也不新增来源 noalias 承诺。

仍采用小区间插入排序、三数取中有界分区、只递归较小分区、深度耗尽堆排序回退。比较器成本之外最坏 O(n log n) 次比较、O(log n) 辅助栈，并保存一份实际大小的比较器；排序自身无新增堆分配，比较器自己的资源按实际发生计数。本轮短正确性检查不构成 Rust 性能／内存或相对 GC 速度的验收。

## 验证与示例

共同语法核对标量／聚合排序结果、完整值保存、查询复用、具名参数、单次求值与空／单元素、泛型／接口继承、条件／switch 和已有 Comparison 重载。独立检查可变状态快照、回调资源、初始化及来源冲突。

原生仅运行短组合、第二次比较 panic 与强制堆排序回退检查；后者由测试专用 IR 入口读取同一状态位置的累计调用数，不新增生产 API。关联回归限原有排序与比较器查询的短检查，不运行完整回归、旧原生矩阵、长性能校准或历史回放。实际批次与失败修正记录见 [进度](../进度.md)，示例见 [comparer-sort](../../examples/comparer-sort/README.md)。
