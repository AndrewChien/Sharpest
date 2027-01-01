# RFC 0269：LastIndexOfAny 反向多候选搜索

状态：原型。扩展 [三值及候选集合 IndexOfAny](0260-index-of-any-overloads.md)、[IEquatable 相等](0267-equatable-sequences.md)和 [反向单值搜索](0268-reverse-sequence-search.md)，服务连续存储解析和分隔值查询。

## 接口与结果

Span<T>／ReadOnlySpan<T> 支持以下扩展形式：

```csharp
int two = source.LastIndexOfAny(value0, value1);
int three = source.LastIndexOfAny(value0, value1, value2);
int dynamicValues = source.LastIndexOfAny(values);
```

返回当前输入视图中等于任意候选的最大下标；空输入、空候选或没有匹配时返回 -1。先按来源下标选择最后命中，不能按某一候选优先而返回较早的来源匹配。切片下标相对于当前切片，List 可通过已有 CollectionsMarshal.AsSpan 显式查询有效前缀。

元素支持已有整数、目标位宽整数、char、bool、float／double和名义实现 System.IEquatable<T> 的非借用 Copy 用户结构体。浮点按默认值相等，NaN 彼此相等，正负零相等；char 比较完整 UTF-16 码元。用户相等沿 RFC 0267 的完整快照、泛型／继承接口和记录合成 Equals 规则；含可空字段的 Copy 元素可以通过已有数组或 List 来源使用，不放宽 unmanaged 栈视图构造限制。

固定形式的实参名为 value0／value1／value2，集合形式为 values；允许沿既有规则重排具名实参。values 目标类型为同元素的 ReadOnlySpan<T>，接受已有数组／视图／切片／调用结果／集合表达式等转换。不增加异元素视图转换；单个标量实参不会成为隐式单元素集合。错误形状、重复或未知名称、非法位置混用、ref／in／out及显式方法泛型实参沿 SHP3045；类型不匹配沿 SHP1004 等原诊断。已匹配 IEquatable 的非 Copy／借用结构体沿 SHP3057。

不新增 SearchValues<T>、外置 IEqualityComparer、LastIndexOfAnyExcept、Array／MemoryExtensions 静态搜索、接口对象／装箱或 class／拥有／借用元素相等。用户类型上的普通同名方法与其他适用类型上的扩展方法保持原绑定。

## 求值、短路与来源

接收者先求值，全部实参按源码顺序各求值一次，再开始搜索。空输入／空候选和首个已访问元素命中也不跳过任何实参效果。固定候选按保存的源码顺序尝试；候选视图按自身下标递增尝试。source 下标递减，找到匹配后不访问更小的来源下标；当前元素匹配后不再调用其他候选的用户 Equals。

用户结构体的每次比较都使用“源元素新快照.Equals(候选新快照)”。同一来源元素对不同候选的比较也重新取得接收者快照，完整字段传值，接收者和形参的修改不回写来源、候选或调用者针值。保留用户 Equals 的分配、调用及 panic 等效果，丢弃返回值不消除这些效果。不把重叠或相同指针当作一定匹配，也不要求与 .NET 拥有完全相同的回调轨迹；建议使用只读、一致的相等实现。

输入与候选都保持只读借用，允许存储重叠。来源保护覆盖实参求值及完整搜索，不能通过实参修改、移动、替换或消费正在使用的来源。可写视图按现有规则重借用，不绕过其拥有者的活跃借用。查询结果不保存来源，查询后恢复原有权限。临时拥有实参的分配和正常完整表达式释放照常发生，不计为搜索算法的辅助存储。

空输入或空候选均不读取两侧元素、不调用 Equals。视图局部仍须在声明处绑定来源；LIR 确定赋值继续检查输入 Place、候选 Place和所有按值候选。

## 实现与资源

固定形式复用 HirIndexOfAny／LirIndexOfAny 的 Reverse；候选视图给 HirIndexOfAnyValues／LirIndexOfAnyValues 增加相同方向标记。借用返回遍历、来源检查、确定赋值及结果范围 [-1, int.MaxValue] 沿原有操作；Lowering 在实参求值后保留真实来源与候选 Place，不物化候选集合。

固定标量复用逆向单值 helper 的有界 128 位块，将二／三个候选比较掩码合并后取最高匹配 lane。候选视图与正向生成器共用结构，每个完整来源块逐个广播候选，合并全部命中掩码后再选择最大下标；不能在首个候选命中某个较低 lane 后提前返回。最后的不足整块前缀按来源下标递减、候选下标递增逐元素比较。

只有 cursor 足够容纳完整向量块才递减并加载；所有加载 align 1，候选仅有界标量加载，不写入输入或候选，不越过任何逻辑视图边界。非零掩码用 ctlz 选择最高位，16 位元素继续还原双 bit 的 lane 表示。长度和内部游标使用 64 位，结果为 int。搜索与已有位操作共享去重后的 intrinsic 声明；helper 按实际存储类型、候选形状和方向生成。

用户相等 helper 的身份包括方法、候选形状和方向，正／反向及单／多候选可在同一模块共存。来源反向游标与候选正向游标独立，具体 Equals 静态调用，不产生接口对象、装箱或适配对象。快照使用私有栈位置，不附加纯函数、仅参数内存、willreturn 或 noalias 等过强属性。

双／三值搜索最坏 O(n)，候选视图最坏 O(n*m)，另计用户 Equals 成本；辅助存储为 O(1)，使用用户结构体时另含 O(sizeof(T)) 快照。搜索不创建候选数组、哈希表、预处理表或缓存，不新增堆分配。

## 验证范围

仅运行直接相关的短检查：全部已有标量位宽、NaN／符号零、最大下标与候选顺序、切片与只读重叠、具名和空输入求值、临时实参清理、List 有效前缀、名义／泛型／记录及完整快照、初始化和来源借用拒绝。原生为一个短组合、少量未使用结果的用户 panic，以及复用已有 byte／char／double 小规模双输入守卫页检查；不运行旧完整字母表或长性能矩阵。

实际批次、失败与修正见 [进度](../进度.md)，可执行示例见 [last-index-of-any](../../examples/last-index-of-any/README.md)。Rust 仍是性能、内存及生成代码质量主对照，本功能与资源验证不构成整体性能验收。
