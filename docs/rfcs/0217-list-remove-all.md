# RFC 0217：Predicate 与 Copy List 批量删除

状态：原型。接续[无捕获委托](0140-noncapturing-delegates.md)和[标量按值删除](0216-list-scalar-remove.md)，提供 Predicate<T> 及 List<T>.RemoveAll(match)。批量删除使用一次稳定压缩，避免循环逐项删除所需的重复后缀搬移。只读的 Exists／TrueForAll 及 FindIndex 范围查询接续见 [RFC 0218](0218-list-predicate-queries.md)。

## Predicate 类型

~~~csharp
Predicate<int> even = static value => value % 2 == 0;
bool accepted = even(obj: 4);
List<int> values = new(8) { 1, 2, 3, 4 };
int removed = values.RemoveAll(match: even); // 2；剩余 1、3，容量仍为8。
~~~

System.Predicate<T> 接受一个按值 T，返回 bool。直接调用和 Invoke 的形参名称为 obj；普通类型限定和别名沿用既有规则。它与 Func<T,bool> 及用户委托具有不同的名义身份，不因函数签名相同而隐式互转；类型缓存、重载、泛型推断和替换均保留这一身份。自然 lambda 的无目标类型推断仍使用既有 Func／Action 规则。

沿用非空 Copy 函数指针表示，Windows x64 大小／对齐均为8 B，不分配委托包装对象；null 和 default 不能构造有效 Predicate 值。支持已有的无捕获 lambda、静态方法组、泛型方法组、参数、返回和局部存储。普通按值调用仍使用 T 自身的复制或移动规则；Predicate 的存在不使拥有 T 变为 Copy。捕获、实例方法组、多播、变型和 CLR 委托 ABI 不在本轮范围。

## RemoveAll 契约

接受单个按值位置实参或 match: 具名实参，其类型为元素 T 对应的 Predicate<T>；返回删除数量 int，结果可忽略。支持已有 Copy 元素，包括标量、枚举、Copy struct／记录、元组、可空 Copy 值、委托和零大小值。开放泛型 T 需要已有规则能够证明 Copy，例如 unmanaged 约束；普通 T 或仅 struct 约束不保证不含拥有字段。

接收者先求值一次，match 表达式随后求值一次，即使集合为空也如此。只访问调用开始时 Count 内的已初始化元素，按原下标从左到右各调用一次谓词；true 删除，false 保留。保留值维持原顺序，最终 Count 减少返回值，Capacity 和缓冲区保持；不读取备用容量、Clear 后或旧末尾槽的历史内容。空集合不调用谓词，返回0。

谓词按值接收元素副本。修改 Copy struct 形参不能修改原元素，也不能把修改后的形参作为保留值写回。删除算法自身不分配、重分配或缩容，没有中间元素缓冲区；谓词函数体的显式分配、释放与计算成本仍由函数体决定。零大小元素也按 Count 次数调用，不能因无存储而省略回调。

## 借用与失败

接收者必须已初始化、未移动且可写。match 表达式求值前预留两阶段独占借用，允许在构造谓词期间临时 in 查询同一集合，但不能修改、扩容、清空、消费或释放来源。求值后激活借用，保持到完整压缩和 Count 更新结束。

in／ref readonly 接收者、活跃元素引用或集合视图阻止删除，即使谓词返回全 false。拥有元素不能被隐式复制给按值回调，因此 List<class>、List<string> 和内含拥有字段的 struct 等报告 SHP3057；这不影响已有 RemoveAt／RemoveRange 对拥有元素的显式删除能力。形状错误为 SHP3015，只读来源为 SHP3006，其他转换、确定赋值、移动及借用冲突沿既有诊断。

谓词中的 panic 沿既有致命终止语义，不展开栈、不返回部分删除结果，也不承诺恢复集合后继续执行。部分保留槽可能已搬移；未来引入可恢复异常或可重入清理时须重新设计该契约。静态拒绝的空／默认谓词不映射为 CLR ArgumentNullException。

## 原生实现

新增 HirListRemoveAll 表达 int 结果，借用返回分析遍历接收者及谓词表达式。独立解释器保存一次函数地址，按原有效前缀调用，并独立压缩和标记无效末槽。

Lowering 保存原 Count、读取游标和保留游标。每轮读取一个 Copy 值、调用已有间接 LirCall；保留且两游标不同时只写入一次该值。生成地址满足 0 <= kept <= read < 原 Count，之前的写入不会触及未读元素；仅对这些编译器私有索引证明边界，不关闭用户下标检查。扫描结束后用已有 LirListRemoveRange 去掉末尾无效区并更新 Count，零删除同样合法。两阶段借用覆盖整个过程。

新增 Predicate 只复用已有函数指针 ABI；批量操作不新增 LIR 指令、LLVM helper、集合布局或隐藏运行库依赖。算法自身扫描和搬移为 O(n)，另加谓词成本，额外存储为游标和当前值副本。这不替代 Rust 性能、内存或相对 GC 速度验收。

## 验证与入口

固定 Roslyn4.14.0／C#12 实执行核对共同结果；独立 HIR 核对顺序、容量、资源和 panic 次序，回调中的显式分配核对调用次数。少量 release 原生组合覆盖标量、泛型、聚合和零大小元素，执行限时10秒，不展开配置矩阵。具体短测范围和失败记录见[进度](../进度.md)，示例见 [list-remove-all](../../examples/list-remove-all/README.md)。
