# RFC 0278：System.Array 首末匹配查询

状态：原型。补充根设计第5.5节的数组 API，复用现有范围搜索与默认相等实现。

## 接口与结果

```csharp
int[] values = { 7, 1, 7, 3, 7 };
int first = Array.IndexOf(values, 7, startIndex: 1, count: 3); // 2
int last = Array.LastIndexOf(values, 7, startIndex: 3, count: 3); // 2
```

开放泛型 IndexOf<T> 和 LastIndexOf<T>，两者均有 (T[] array, T value)、(T[] array, T value, int startIndex)、(T[] array, T value, int startIndex, int count) 三种形式，返回 int。支持类型参数推断／显式 T、具名参数重排、普通／全局导入、别名、静态导入和源码遮蔽。

IndexOf 按下标递增返回首个相等项，LastIndexOf 按下标递减返回末个相等项；结果始终是完整数组的绝对下标，无匹配返回 -1。不要求数组有序，窗口外的相等元素不能影响结果。startIndex／count 与 Array.Sort／BinarySearch 的 index／length 名称不同，不混用。

正向范围要求 0 <= startIndex <= Length、0 <= count <= Length - startIndex。省略起点从0开始，省略数量搜索至末尾，末端空窗口合法。空数组仍检查参数，仅正向起点0、有效数量0合法。

反向起点包含在查询内。非空数组要求 0 <= startIndex < Length、0 <= count <= startIndex + 1；省略起点取 Length - 1，省略数量搜索至下标0。count=0 也验证起点。空数组的反向查询单独处理：显式起点允许 -1 或0，显式 count 必须为0，返回 -1。这是 Array 自身规则，不复用 List.LastIndexOf 的空集合放行规则。

全部显式参数求值完成后再校验范围；即使来源为空或范围非法，也不跳过针值和其他参数效果。非法范围沿已有致命 panic，原生退出70，不实现 CLR 异常包装或恢复；丢弃查询结果也不能删除检查。

## 相等与迁移边界

元素须为非借用 Copy，当前默认相等支持整数、目标位宽整数、char、bool、float／double、枚举，以及名义实现 System.IEquatable<T> 的用户结构体。浮点使用默认值相等，NaN 相等、正负零相等；枚举按底层完整位模式相等，未命名值合法。支持已有泛型／继承接口、宽结构体和含可空字段的结构体；闭合、非借用 Copy 只读记录按 [RFC 0279](0279-record-equatable-contract.md) 自动登记 `IEquatable<Self>`，复用已合成的 Equals，无需显式接口声明。

用户相等使用“来源元素新快照.Equals(针值新快照)”，每次重新建立完整接收者，不把可变状态回写来源或调用者。正向首个／反向末个相等项立即短路；用户 Equals 的分配、调用及 panic 效果保留。零大小元素也按逻辑下标参与比较。

unmanaged 用户模板可保留 Array 查询，具体化后仍检查实际元素是否有默认相等；IEquatable 结构体可使用 unmanaged, IEquatable<T>。无约束 T 不自动获得 Copy。缺少默认相等沿SHP3045，非Copy／借用元素沿SHP3057，错误实参形状／推断沿普通重载诊断。

不新增普通结构体的隐式逐字段 ValueType.Equals、可空元素本身的默认相等、class／拥有元素查询、IEqualityComparer、接口值／装箱、非泛型 System.Array 基类重载或多维数组入口。Array 枚举查询不扩大直接 Span 枚举相等 API 或一般枚举运算。

## 借用、实现与资源

查询共享借用数组，允许 in／ref readonly、并存只读视图、字段、锯齿行、ref返回位置及临时来源，不消费／修改来源。array 实参可以出现在源码参数的前、中、后，在其实际求值位置取得借用；其后的参数可共享读取，不能修改、替换、移动或消费来源。返回下标不保存借用，调用后可恢复权限；临时来源沿完整表达式清理。方法组转换沿其他数组借用算法拒绝SHP3058，避免普通按值委托丢失借用契约。

Runtime/Array.sp 提供六个源码重载。只登记内嵌 AST 的真实声明，开放模板中的内部 Span 查询可暂存未知 T，实际调用与具体化仍验证元素。用户同名源码或伪造运行库路径不取得可信待遇。

复用已有 HirListIndexSearch 范围节点，数组的参数求值次序以 -1 标记来源，其余位置为 value／startIndex／count。BorrowReturns、Lowering 和解释器按同一次序遍历；原 List 入口保持接收者先求值。数组空反向范围在独立分支校验，其余范围构造只读视图并使用现有 LirIndexOfAny 的 Single／Reverse 形式，命中后还原绝对下标。

不新增搜索指令、LLVM 算法、运行时对象或缓冲区副本。原生复用已有有界向量／标量搜索和 Equals 静态调用；最坏 O(count) 次比较，标量辅助空间 O(1)，用户元素快照按 sizeof(T) 计入。查询自身不新增堆分配，来源构造、参数和 Equals 成本分别计入。这些功能与资源检查不代表 Rust 性能／内存或相对GC速度目标已达成。

## 验证

仅运行直接相关短检查：标量、NaN／零、枚举、首末重复命中、绝对范围结果、空／末端窗口、反向空数组起点、极值计数、具名求值及快照、来源借用和具体化证明。原生限一个有效短组合和一个未使用结果的零大小空数组非法范围；不运行旧原生矩阵、长性能校准或全仓回归。实际批次与失败写入 [进度](../进度.md)，示例见 [array-index-search](../../examples/array-index-search/README.md)。
