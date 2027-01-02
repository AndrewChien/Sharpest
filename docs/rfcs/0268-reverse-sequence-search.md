# RFC 0268：Contains 与反向序列搜索

状态：原型。扩展 [单值搜索](0089-index-of.md)和 [IEquatable 元素搜索](0267-equatable-sequences.md)，复用既有默认相等、来源借用及快照规则。

## 接口与范围

| 接口 | 结果与范围 |
| --- | --- |
| Span<T>／ReadOnlySpan<T>.Contains(value) | 是否存在相等元素；空输入为 false |
| Span<T>／ReadOnlySpan<T>.LastIndexOf(value) | 当前视图内最大匹配下标；空或未命中为 -1 |
| List<T>.LastIndexOf(item) | Count 有效前缀内最大匹配下标 |
| List<T>.LastIndexOf(item, index) | 从包含在范围内的 index 向零搜索，返回集合绝对下标 |
| List<T>.LastIndexOf(item, index, count) | 搜索闭区间 [index - count + 1, index]，返回集合绝对下标 |

元素覆盖已有整数、目标位宽整数、char、bool、float／double，以及名义实现 System.IEquatable<T> 的非借用 Copy 用户结构体。支持宽结构体、含可空字段的 Copy 元素、泛型与继承接口，以及显式实现接口的只读记录合成 Equals；底层数组、栈视图和 List 的元素构造限制各自保持。可空字段不会使结构体自动满足现有 unmanaged 栈分配约束。

Span 实参名为 value；List 依次为 item、index、count。支持具名实参重排，形参数量由实际重载确定；错误名称、重复名称、非法位置混用、ref／in／out、显式方法泛型实参拒绝。用户类型与其他适用类型上的普通同名方法／扩展方法保持原分派。

LastIndexOfAny 的后续双值／三值／候选视图形式见 [RFC 0269](0269-last-index-of-any.md)。List.IndexOf 的后续正向范围重载见 [RFC 0270](0270-list-index-ranges.md)。Array.IndexOf／LastIndexOf 的泛型静态入口另见 [RFC 0278](0278-array-index-search.md)，空数组反向范围沿其独立规则。本 RFC 不新增 MemoryExtensions 静态调用或外置 IEqualityComparer。接口对象、装箱、class／拥有／借用元素、可空元素本身的默认相等仍未开放。

Span的连续子序列LastIndexOf重载另见 [RFC 0293](0293-span-sequence-search.md)：返回完整匹配起点，空value返回来源Length，单元素接口保持。

## 范围与空集合

非空 List 的 index 必须在 [0, Count)；count 必须在 [0, index + 1]。两参数默认 count 为 index + 1，单参数默认 index 为 Count - 1。count 为零时不调用 Equals，仍验证 index。越界沿 Sharpest 现有致命 panic，不提供 CLR 异常恢复。

为了保持固定 .NET 10.0.10 的迁移语义，空 List 采用各重载自己的规则：

- 单参数完成 item 求值后返回 -1。
- 两参数在全部实参求值后检查 index < Count；因此任何负 int index 均返回 -1，零及正值 panic。
- 三参数在全部实参求值后直接返回 -1，不因 index／count 的数值而 panic。

这些规则仅属于 LastIndexOf，不修改已有 FindLastIndex 或通用逆向范围检查。非空输入先验证范围再读取元素、调用 Equals；不会通过归一化无效参数隐藏错误。返回的 -1 不叠加范围基址。

## 求值、相等与借用

接收者先求值，所有显式实参按源码顺序各求值一次，再执行范围检查和搜索。即使空输入、count 为零、未使用返回结果或首项命中，也不跳过实参效果。

Contains 沿正向单值搜索短路；LastIndexOf 从最大候选下标递减，首个匹配即返回。用户结构体每个已访问元素调用一次“源元素新快照.Equals(针值新快照)”，完整值传入；接收者与形参的修改不回写源元素或调用者针值。Equals 的临时分配、调用和 panic 等效果保留，不能因丢弃返回值消除调用。建议使用只读、一致的相等实现，不依赖与 .NET 相同的内部回调轨迹。标量默认相等保持 NaN 与 NaN 相等、正负零相等。

查询只读借用来源，覆盖全部实参求值与相等调用；不能在参数求值期间替换、消费或独占修改同一来源。允许 in／ref readonly List 查询，返回 int／bool 不延长借用，查询后可以修改或移动来源。借用、初始化与 Copy 诊断沿既有规则，List 形状错误使用 SHP3015、Span 使用 SHP3045，已匹配的非 Copy／借用结构体使用 SHP3057。

## 降级与代码生成

HIR／LIR 的单值搜索保存 Reverse 方向，Contains 复用 ReturnsFound；方向参与用户相等 helper 的身份，正／反向查询可在同一模块共存。List 的 HIR 另保存按形参位置排列的参数和源码求值顺序；LIR 在空集合分支之外复用现有逆向范围视图，命中后将相对下标加范围起点还原绝对下标。范围视图只是借用头，不复制或反转数据。

标量 LLVM 使用 128 位逆向向量块。cursor 从长度开始，仅在 cursor >= lane 数时读取 [cursor - lane 数, cursor)，未命中继续向前；最后处理不足一块的前缀。非零匹配掩码用 ctlz 选最高匹配位，16 位元素沿现有每 lane 两位的表示还原下标。向量 load 使用 align 1，不越过逻辑视图边界；零长度不读指针。搜索与普通位操作共享去重后的 LLVM intrinsic 声明。

用户相等逐元素有界读取，直接静态调用具体 Equals；新快照使用私有栈位置，不使用装箱、虚表或适配对象。helper 不附加纯函数、仅参数内存、willreturn 或 noalias 等过强承诺。

搜索最坏 O(n) 次默认相等比较，另计用户 Equals 的成本；标量辅助空间 O(1)，用户结构体快照辅助空间 O(1 + sizeof(T))。算法不新增堆分配，用户 Equals 的分配单独计入资源。

## 验证边界

只运行直接相关的短检查：共同 C# 语义、各标量位宽、浮点 NaN／符号零、切片和 List 范围下标、空集合差异、具名求值顺序、来源借用与初始化拒绝、用户相等完整快照与效果，以及正／反向和位操作在同模块共存。原生检查包括一个短组合、少量未使用结果的 panic，以及四种存储宽度的小规模守卫页边界读取检查。

可执行示例见 [reverse-sequence-search](../../examples/reverse-sequence-search/README.md)，实际批次与修正见 [进度](../进度.md)。Rust 仍是性能、内存和机器码主对照；本 RFC 的功能正确性与资源检查不宣称已完成 Rust 性能验收，也不开展长时间校准或完整历史回放。
