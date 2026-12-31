# RFC 0167：动态集合元素的引用返回

状态：原型。扩展 [RFC 0013](0013-borrow-returns.md)／[RFC 0037](0037-multi-source-borrow-returns.md) 的来源推断，将 [RFC 0152](0152-jagged-owned-arrays.md) 对数组元素的完整锚点保护用于一般受支持的集合元素。计算属性和索引器沿用 [RFC 0166](0166-reference-getters-indexers.md)。

## 声明与结果

数组、Span／ReadOnlySpan 和内建 List 的动态元素位置可以作为 ref／ref readonly 返回值，包括泛型元素、锯齿数组、元素字段及合法调用的转发。

```csharp
static ref T At<T>(ref T[] values, int index) => ref values[index];
static ref readonly T Peek<T>(in T[] values, int index) => ref values[index];
static ref T At<T>(Span<T> values, int index) => ref values[index];
static ref readonly T Peek<T>(ReadOnlySpan<T> values, int index) => ref values[index];

class Buffer
{
    public int[] Values;
    public ref int this[int index] => ref Values[index];
}
```

结果保持真实元素地址，可用于读取、赋值、增减、引用局部和 in／ref／out 参数。索引、接收者和返回调用只求值一次；复合赋值先保存实际地址与旧值，再求右侧。原有负数、上界及从末尾索引的检查仍发生在形成元素地址之前，返回指针不会绕过边界检查。

Span 形参按值传入借用句柄，不转交底层存储。可写 Span 元素可以产生可写引用，ReadOnlySpan 只能产生只读引用。Sharpest 的 in 数组冻结其传递负载，因此只能从中取得 readonly 结果；不能以 C# 允许的其他别名行为绕过本项目的只读契约。

Sharpest 的内建 List 已允许把元素当作借用位置，这项引用返回沿用该规则。C# 的 List 索引器按值返回，比较程序须显式改用 CollectionsMarshal.AsSpan(list)[index] 取得对应位置；这只是共同值语义的适配，不表示两种语言的别名、增长或寿命规则相同。

## 来源锚点与寿命

动态索引不形成独立的编译期拥有路径。推断沿接收者找到原借用输入及其固定字段，将该候选标记为 IsWholeSource，保守保护完整的集合锚点：

- 直接借用数组或 Span 输入，保护其全部存储；不能凭不同常量索引认定不相交。
- 从 this.Values 返回元素时，保护 Values 子树及使地址有效的祖先，仍允许不相交的普通字段写入。
- 锯齿索引、元素字段、局部切片、转发和有锚点递归保留该锚点，不把元素字段索引拼到外层集合句柄上。
- 多个候选保护全部可能来源；即使选择条件是常量，也不丢弃其他候选或放松开放模板检查。

来源活跃时，不能覆盖／移动其拥有者、通过其他别名写入同一集合、清空 List，或执行可能增长搬迁的 List 操作。最后使用结束后恢复相应权限。当前不提供元素区间不相交证明或 split API。

局部拥有数组、按值拥有参数、函数自己的栈缓冲区、临时拥有数组及无锚点递归仍不能返回借用。把局部地址隐藏在条件引用或转发调用中同样拒绝。调用者自己的 stackalloc 可以经 Span 参数借用并在调用者内使用，不能继续逃出创建栈存储的函数。

已有静态只读 Span 数据可提供独立静态元素引用，仍仅允许只读访问；不会因此产生可写静态存储。借用聚合的视图字段可以提供元素引用，按其既有保守来源规则保护全部底层输入。ref Span／借用聚合句柄返回本身仍未开放。

## 拥有元素与实际表示

拥有元素及其拥有字段不能直接按值移出，引用转发也必须保留 SHP3014 元素来源限制。可以覆盖整个元素并清理旧值，或调用在所有正常返回路径恢复有效值的 ref 函数接管旧拥有值。返回借用不克隆元素，也不产生额外释放责任。

HirIndex 的来源推断统一使用完整锚点。LIR 继续由 LirElementAddress 计算实际元素指针；引用调用结果由 ReferenceValue 保存，Place 的 ElementDepth／Provenance／Alternatives 保存元素性质及规范来源。真实指针用于解引用，规范来源只用于权限、初始化和拥有分析。没有新增运行时来源表、索引元数据或元素包装对象。

函数退出时，按值借用参数仍代表调用者存储。确定赋值分析与所有权分析一致：其 StorageDead 不在引用返回终结器检查前使输入失效；普通局部和拥有参数继续按原有规则结束。来源推断仍负责拒绝本函数存储逃逸，不能将这条规则扩成“所有 Span 局部永不失效”。

## 范围与验证

接口 getter／方法的 BorrowedFrom、泛型开放体、只读权限、临时来源检查和 C ABI 限制沿用原契约。按值调用的数组到视图及 Span<T> 到 ReadOnlySpan<T> 元素推断见 [RFC 0168](0168-span-call-inference.md)，无需仅为这些转换显式提供类型实参。仍不支持动态接口值、ref 视图句柄、一般来源相关性细化，或用某次运行的索引值证明不同元素互不干扰。

[元素引用示例](../../examples/element-references/README.md)展示数组索引器和调用者栈缓冲区。ElementReferenceReturnTests 覆盖共同 C#／适配后的 List 值、独立 HIR 资源计数、泛型与来源转发、只读／拥有／寿命拒绝、LLVM 指针结构、少量 Dev／Release 原生结果和越界 panic。相关短测与首次集成失败写入[进度](../进度.md)；没有由这些功能检查推导 Rust 吞吐、总内存或编译速度已经达标。
