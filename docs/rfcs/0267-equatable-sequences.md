# RFC 0267：IEquatable 元素搜索与序列相等

状态：原型。扩展 [单值搜索](0089-index-of.md)、[多值搜索](0260-index-of-any-overloads.md)、[List 搜索](0204-list-scalar-search.md)、[按值删除](0216-list-scalar-remove.md)和 [SequenceEqual](0067-scalar-sequence-equal.md)，复用比较接口的名义身份与静态分派。

## 接口与支持范围

```csharp
struct Row : IEquatable<Row>
{
    public int Key, Tag;
    public readonly bool Equals(Row other) => Key == other.Key;
}

Span<Row> rows = stackalloc Row[]
{
    new() { Key = 1, Tag = 10 },
    new() { Key = 7, Tag = 70 }
};
int index = rows.IndexOf(new Row { Key = 7 }); // 1，Tag 不参与相等
int any = rows.IndexOfAny(new Row { Key = 9 }, new Row { Key = 7 });
ReadOnlySpan<Row> read = rows;
ReadOnlySpan<Row> needles = read[1..];
int fromView = read.IndexOfAny(needles);
bool same = read.SequenceEqual(read);
List<Row> list = new() { new() { Key = 7, Tag = 70 } };
bool found = list.Contains(new Row { Key = 7 });
bool removed = list.Remove(new Row { Key = 7 });
```

支持非借用 Copy 用户结构体名义实现 `System.IEquatable<T>`，T 为元素自身类型，提供 public 实例方法 `bool Equals(T other)`，形参和结果均按值传递。普通同名方法、其他命名空间的同名接口和 `IEquatable<其他类型>` 不构成契约；不按字节相同、字段相同或用户 `==` 运算符替代 Equals。

接口是内嵌普通源码 `Runtime/Equality.sp`，源码出现 IEquatable 或只读记录，且未提供同全名、同泛型元数声明时注入。支持宽结构体、含可空字段的 Copy 结构体、泛型结构体、继承接口和 `where T : unmanaged, IEquatable<T>`。闭合、非借用 Copy 只读记录按 [RFC 0279](0279-record-equatable-contract.md) 自动登记该接口并复用已有合成 Equals，显式／继承声明去重；其字段仍须满足现有记录比较约束，不开放覆盖记录合成成员，拥有记录和含不透明类型参数的开放记录不自动获得按值接口。

| 操作 | 参数与结果 |
| --- | --- |
| Span／ReadOnlySpan.IndexOf(value) | 首匹配下标，未命中或空输入为 -1 |
| Span／ReadOnlySpan.IndexOfAny(value0, value1[, value2]) | 等于任一候选的最小输入下标，未命中为 -1 |
| Span／ReadOnlySpan.IndexOfAny(values) | values 为同元素只读视图，空输入／候选或未命中为 -1 |
| Span／ReadOnlySpan.SequenceEqual(other) | 同长度且逐项相等为 true；双方空为 true |
| List.IndexOf(item)／Contains(item) | 仅查询 Count 前缀，返回首下标／是否匹配 |
| List.Remove(item) | 删除首个匹配项并返回 true；否则 false；有序搬移完整后缀，容量不变 |

具名参数沿已有名称及形状规则，可重排 IndexOfAny 的具名值实参。Span.Contains 与 Span／List.LastIndexOf 的后续契约见 [RFC 0268](0268-reverse-sequence-search.md)。反向多候选 LastIndexOfAny 另见 [RFC 0269](0269-last-index-of-any.md)。List.IndexOf 范围重载另见 [RFC 0270](0270-list-index-ranges.md)。Array.IndexOf／LastIndexOf 的泛型静态入口另见 [RFC 0278](0278-array-index-search.md)。静态 MemoryExtensions 调用、本 RFC 实例形式的显式方法泛型实参、接口值／装箱／动态分派、外置 IEqualityComparer、可空元素本身的默认相等及 class／拥有／借用元素尚未开放。内建标量仍用原有默认相等与向量路径，包括 NaN 相等、正负零相等。

## 求值、短路与快照

接收者先求值，实参按源码顺序各求值一次；空输入、空候选、长度不同及提前命中也必须先完成全部实参求值。搜索按输入下标递增；多候选在当前元素匹配后停止，找到首个输入匹配后不继续搜索。固定值候选沿保存的源码顺序尝试，候选视图沿其下标递增；不承诺与 .NET 相同的回调次数、候选顺序或轨迹。

每次相等调用均执行“源元素新快照.Equals(候选新快照)”；SequenceEqual 使用左元素新快照作为接收者。同一元素与多个候选比较时也重新取得接收者快照，不让上一候选留下的可变状态影响下一候选。修改接收者或按值形参不回写来源、候选缓冲区或调用者针值，方法自身的临时分配及其他效果仍发生。与 C# 迁移时不应依赖可变值接收者的回写或具体调用轨迹，建议使用只读且满足自反、对称、传递与一致性的 Equals。

SequenceEqual 在长度不同或双方空时不调用 Equals，其余情况逐项调用并在首个不相等处短路。即使两侧数据指针相同，也不能据此跳过可能有副作用的用户 Equals。空候选搜索不读取源元素、不调用 Equals。单值搜索每个已访问元素仅调用一次；不能因为既有标量 LIR 复用两个相同针值而重复回调。

Equals 可以分配临时资源、调用其他方法或 panic；即使结果被丢弃也保留效果，临时资源正常清理。panic 沿现有致命失败退出，不实现 CLR 异常包装、捕获恢复或 Remove 的异常保证。

## 借用与所有权

查询只读借用全部来源，借用覆盖实参求值和完整回调过程。只读候选／序列允许重叠；已有可写视图需要从同一视图再借用，不能绕过活跃可写视图去重新借用其拥有者。in／ref readonly List 可以查询。返回 int／bool 不延长来源借用，查询后可恢复原有修改或移动权限。

Remove 沿现有两阶段独占预留，在实参执行后激活，再查询和有序删除；不能借 item 求值替换或移动正在使用的 List。未命中和空集合也需要可写来源。Copy 元素按值快照不形成隐式拥有复制，已匹配结构体契约的非 Copy／借用元素报告 SHP3057；缺少契约和错误形状沿 SHP3045（Span 搜索）、SHP3037（SequenceEqual）或 SHP3015（List），只读删除、初始化及来源冲突沿原诊断。

## 实现、资源与验证

HIR／LIR 在既有操作上保存选定的具体 Equals，来源 Place、Inputs、借用返回和确定赋值检查保持。LIR 单值搜索另保留 Single 标记，List.Remove 先调用同一单值查询再复用 RemoveAt 搬移。解释器统一按完整 RuntimeValue 比较，用户调用计入步骤预算。

LLVM 按实际方法身份和候选形状生成 helper，直接调用具体 Equals；接收者保存在私有栈位置，无接口对象、虚表、装箱或适配对象。用户相等路径逐项有界读取，align 1，不读填充字节猜测相等，不新增 noalias、纯函数、仅参数内存或 willreturn 承诺。固定候选搜索、List 查询与 SequenceEqual 的最坏比较次数为 O(n)，候选视图为 O(n*m)，另计用户比较成本；Remove 搬移后缀为 O(n)。辅助存储随实际元素大小，为 O(1 + sizeof(T))，算法不新增堆分配。未优化模块可能保留未引用的堆运行库定义，不能把声明或未调用定义当作查询发生分配的证据。

短检查覆盖共同 C# 语法结果、名义身份／泛型／继承接口、记录合成 Equals、宽／含可空字段／零大小值、完整字段与有效前缀、重叠只读来源、具名求值顺序、初始化和借用拒绝。独立检查可变快照、实际资源计数及用户效果属性；原生仅运行一个短组合和少量未使用结果的 panic。验证批次与失败修正见 [进度](../进度.md)，可执行示例见 [equatable-sequences](../../examples/equatable-sequences/README.md)。Rust 仍是性能、内存及机器码主对照，本功能检查不构成整体性能验收。
