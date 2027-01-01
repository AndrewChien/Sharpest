# RFC 0264：结构体 IComparer 与自定义顺序二分查询

状态：原型。扩展 [RFC 0261](0261-binary-search.md)，连接 [RFC 0263](0263-comparison-sort.md) 的自定义排序与后续查询。

## 接口与范围

```csharp
using System;
using System.Collections.Generic;

struct Descending : IComparer<int>
{
    public readonly int Compare(int x, int y) => x > y ? -1 : x < y ? 1 : 0;
}

ReadOnlySpan<int> keys = [9, 7, 3];
int hit = keys.BinarySearch(value: 7, comparer: new Descending()); // 1
List<int> list = new(8) { 9, 7, 3 };
int missing = list.BinarySearch(item: 8, comparer: new Descending()); // ~1
```

支持 `Span<T>.BinarySearch(value, comparer)`、`ReadOnlySpan<T>.BinarySearch(value, comparer)` 和 `List<T>.BinarySearch(item, comparer)`。两个参数均按值传入，可使用源码顺序不同的具名参数。Span 单参数默认顺序重载仍用 `comparable`，双参数使用 `value`；List 均使用 `item`。

元素与比较器必须为非借用 Copy 值。比较器须名义实现 `System.Collections.Generic.IComparer<T>`，提供 `public int Compare(T x, T y)` 实例方法，不能仅按同名方法进行鸭子类型匹配。元素支持已有标量、枚举、Copy 结构体／记录／元组／可空及零大小值。比较器支持实例字段、可变或只读方法、泛型结构体及继承接口中的契约；泛型方法可用 `where T : unmanaged` 和 `where C : unmanaged, IComparer<T>` 保证开放模板的 Copy 与接口条件。

编译器在词法上使用 `IComparer` 且源码未声明同全名、同泛型元数类型时注入普通源码接口，签名为 `int Compare(T x, T y)`。接口沿现有具体化、实现检查及静态分派流程处理。本原型不开放泛型方差、接口值／装箱／动态分派、class 比较器、拥有型比较器或拥有／借用元素的按值比较。List 双参数与后续四参数范围形式按 [RFC 0271](0271-list-binary-search-ranges.md) 支持 null／无类型 default 字面量选择默认顺序；Span 比较器重载仍要求具体结构体，默认顺序使用单参数形式。

List 范围查询另见 RFC 0271；默认用户 IComparable<T> 另见 [RFC 0266](0266-comparable-sequences.md)。Comparer<T>.Default／Create、静态调用与显式方法泛型实参仍未开放。参数形状或缺少匹配的名义比较契约报告 SHP3015（List）／SHP3045（Span）；非 Copy／借用值报告 SHP3057，类型转换、接口实现、初始化与所有权错误使用已有诊断。

## 查询语义

输入须按给定比较器的顺序排列，比较器应提供一致的顺序。每次比较调用 `comparer.Compare(itemAtMid, needle)`，只测试返回值的负／零／正，不作取负或减法，因此接受 `int.MinValue`／`int.MaxValue`。负值向右查找，正值向左查找；命中返回相对当前视图的下标，重复项不保证首项，未命中返回 `~insertionIndex`。List 仅查询 Count 前缀，Count／Capacity 不变。

浮点 NaN／正负零、可空空值、结构体字段等顺序完全由自定义比较器决定。查询不扫描有序性，不修复不一致的比较器；不承诺回调次数、重复项选择或与其他实现相同的比较轨迹。共同语法差分只核对顺序一致用例的搜索结果；可变比较器状态与效果另作 Sharpest 实现契约验证。

接收者先求值并建立只读来源，再按源码顺序各求值一次针值及比较器，即使输入为空也执行两个实参。来源借用覆盖实参求值和全部比较，实参不能移动、替换或可写修改来源，包括嵌套拥有字段；查询结束后恢复权限。具名参数重排不能改变表达式执行顺序或较早实参的值快照。

每次查询保留一份比较器值快照。可变 Compare 方法在该局部快照上累积状态，不能每次比较都恢复初始副本，也不把状态写回调用者的比较器。两个元素参数同样为完整值快照，修改参数不会改动容器。比较器可调用其他函数、分配或 panic，这些效果沿既有规则执行与清理；未使用查询结果不能成为删除这些效果的理由。

## 降低、原生与资源

`HirBinarySearch` 增加可选 Comparer／Compare 和比较器先求值标记；BorrowReturns 遍历新增表达式。`LirBinarySearch` 保留来源 Place、针值和可选比较器 Operand，两个值均进入 Inputs，参与确定赋值与所有权读取；来源沿原有只读位置分析，结果范围保持完整 int。

复用默认查询的有界二分模板，按实际具体 Compare 方法生成 helper。比较器作为值参数传入，在 helper 入口存入一次局部栈位置，以该地址直接调用具体方法；无接口擦除对象、装箱、虚表或比较器环境分配。bool 元素按 i8 存储并转换为 i1 实参，其他元素按实际 LLVM 类型加载完整快照，包括聚合与可空。

low／high 仍为64位游标，检查区间后才加载中点，元素加载使用 align 1；空输入不解引用来源。自定义 helper 不附加 `memory(argmem: read)`、`memory(none)` 或 `willreturn` 等过强效果承诺，默认标量路径保留既有效果标记。解释器也保留独立可变状态位置并调用同一具体 Compare 方法。

查询本身不新增堆分配。比较器成本之外为 O(log n) 次比较、相对元素数量 O(1) 的辅助栈空间；栈上保存的元素和比较器大小计入实际成本。接收者、实参及比较器自身的分配仍按实际发生计数。本轮功能与短正确性检查不构成 Rust 性能／内存、编译速度或相对 GC 速度的验收结论。

## 验证与示例

针对性检查覆盖升／降序命中与插入点、切片、空输入、List 有效前缀、实例状态快照、源码求值与具名参数、标量与聚合 ABI、泛型约束／继承接口、名义身份和错误参数、初始化及来源冲突。解释器资源计数核对查询自身与回调分配，原生短组合核对实际编译执行，并单独验证第二次比较产生的 panic 在结果未使用时仍保留。

只运行当前功能与默认二分查询的短回归，不运行完整回归、旧配置矩阵、长性能校准或历史回放。实际批次、失败修正与范围见 [进度](../进度.md)，可运行示例见 [comparer-binary-search](../../examples/comparer-binary-search/README.md)。
