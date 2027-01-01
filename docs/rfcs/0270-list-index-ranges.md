# RFC 0270：List.IndexOf 范围搜索

状态：原型。扩展 [List 单值搜索](0204-list-scalar-search.md)、[IEquatable 相等](0267-equatable-sequences.md)和 [List 反向范围搜索](0268-reverse-sequence-search.md)，补齐已有 C# List 查询的迁移范围。

## 接口与结果

```csharp
int fromStart = list.IndexOf(item, index);
int inRange = list.IndexOf(item, index, count);
```

从 index 开始，按来源下标递增搜索，返回第一个相等元素在 List 中的绝对下标；未命中返回 -1。两参数形式的 count 为 Count - index，三参数形式只查询半开区间 [index, index + count)。返回值不随起点变为相对下标，未命中的 -1 不叠加起点。原有单参数 IndexOf(item) 的首匹配语义保持。

元素覆盖现有整数、目标位宽整数、char、bool、float／double，以及名义实现 System.IEquatable<T> 的非借用 Copy 用户结构体。浮点沿默认值相等，NaN 彼此相等，正负零相等；char 比较完整 UTF-16 码元。结构体支持已有泛型／继承接口、记录合成 Equals、宽元素及可空字段规则。零大小 Copy 元素也按逻辑下标查询，不据此跳过用户 Equals。

形参名依次为 item、index、count，均按值传递。允许沿既有规则重排具名参数；缺失或重复名称、错误位置组合、额外实参、ref／in／out和显式方法泛型实参使用原形状诊断 SHP3015。实参使用各自目标类型转换；index／count 目标为 int，不新增数值转换规则。未匹配默认相等契约、非 Copy 或借用元素沿既有诊断，不因空范围而放宽静态要求。

Array.IndexOf／LastIndexOf 的泛型静态入口另见 [RFC 0278](0278-array-index-search.md)。不新增静态 MemoryExtensions 搜索、外置 IEqualityComparer、接口对象／装箱、可空元素本身默认相等或 class／拥有／借用元素搜索。普通用户类型上的同名重载保持原方法绑定。

## 范围与求值

合法范围满足：

- 0 <= index <= Count。
- 0 <= count <= Count - index。

index 等于 Count 时，两参数形式或显式 count=0 均合法，返回 -1且不读取元素、不调用 Equals。count 为零也验证 index。空 List 仍执行上述范围检查，仅 index=0 且有效 count=0 合法；不复用 LastIndexOf 的空集合特殊放行规则。

接收者先求值，全部显式实参按源码顺序各求值一次，再检查范围。重排具名参数不会改变表达式的源码求值顺序。空 List、零长度范围、范围无效或首项命中均不跳过已提供的实参效果。无效范围沿现有致命 panic，不实现 CLR 异常捕获恢复；范围检查使用剩余长度判断，不能依赖 index + count 的有符号溢出结果。

查询上界来自 Count，备用容量和 Clear／RemoveAt／RemoveRange 后的旧元素不参与搜索。合法范围之外即使存在相等元素，也不能影响结果。

## 相等、借用与资源

用户结构体每个已访问元素执行一次“源元素新快照.Equals(针值新快照)”，使用完整值。首项相等立即停止，不访问其后的来源；快照接收者及形参的修改不回写来源或调用者针值。用户 Equals 的临时分配、其他调用及 panic 效果保留，丢弃返回值不消除效果；查询本身不创建比较器或适配对象。建议使用只读、一致的相等实现。

查询只读借用 List，覆盖全部实参求值、范围校验及搜索。允许 in／ref readonly 接收者、字段、ref 返回位置和临时拥有集合。不能在 item／index／count 求值期间修改、移动、替换或消费同一来源；活跃的冲突可写视图仍阻止查询。返回 int 不保存来源，调用后可恢复原有修改或移动权限，临时拥有接收者沿正常完整表达式清理。

搜索最坏 O(count) 次比较，另计用户 Equals 成本。标量辅助空间 O(1)，用户元素快照另含 O(sizeof(T))；不复制缓冲区、不新增查询所需的堆分配。List 构造、显式实参及用户 Equals 的资源成本单独计入；零大小元素沿现有存储策略，不假定一定有一次 List 缓冲区分配。

## 实现

将原有反向 List 查询的 HIR、绑定器、Lowering 和解释器概括为带 Reverse 的 HirListIndexSearch，共用形参映射、源码求值顺序、来源借用和结果恢复。单参数正向 IndexOf 保留既有视图搜索路径；正向范围与 LastIndexOf 使用共同范围节点。BorrowReturns 遍历接收者及全部实际实参，独立调用表达式仍合法。

正向 LIR 使用现有 LirNewView 的起点与长度校验，视图仅为只读借用头；复用 LirIndexOfAny 的 Single 形式及选定 Equals。命中后加 index 还原绝对下标，未命中保持 -1。反向分支继续保留 LastIndexOf 自身的空集合检查、逆向范围及下标恢复，不改变 FindLastIndex 语义。

不增加新的 LIR 搜索操作种类、LLVM helper 实现或运行时对象布局。原生复用已有有界标量向量搜索与用户 Equals 静态调用，范围构造不会创建来源副本；初始化、所有权和实际来源检查继续沿用既有指令。

## 验证范围

仅运行直接相关短检查：已有标量位宽、NaN／符号零、向量边界附近范围、窗口外匹配排除、绝对下标、末端和空范围、无效范围及极值、具名求值、List 有效前缀、完整用户快照与效果、泛型／记录／可空字段／零大小值、借用和确定赋值拒绝。原生仅一个范围短组合、少量未使用结果的 panic，以及一项受共用路径影响的已有反向短组合；不重复运行旧原生矩阵或长性能校准。

可执行输入见 [list-index-ranges](../../examples/list-index-ranges/README.md)，实际批次与失败修正见 [进度](../进度.md)。Rust 仍是性能、内存及生成代码主对照，本功能正确性和资源检查不构成整体性能验收。
