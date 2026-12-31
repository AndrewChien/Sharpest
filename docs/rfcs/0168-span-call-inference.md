# RFC 0168：数组与 Span 的调用类型推断

状态：原型。扩展 [RFC 0068](0068-user-generic-methods.md)／[0159](0159-generic-method-overloads.md) 的泛型实参推断，以及 [RFC 0119](0119-extension-methods.md)／[0160](0160-extension-method-overloads.md) 的扩展接收者匹配。复用已有视图转换和 [RFC 0167](0167-element-reference-returns.md) 的元素引用来源。

## 调用契约

按值形参允许以下外层转换参与元素类型推断：

| 实参 | 泛型形参 | 推断 |
| --- | --- | --- |
| U[] | Span<T> | T = U |
| U[] | ReadOnlySpan<T> | T = U |
| Span<U> | ReadOnlySpan<T> | T = U |

相同类型构造继续按原规则推断。支持静态／实例／局部泛型方法、泛型重载、按值扩展接收者和扩展 Deconstruct；具名、可选参数及延后绑定回调沿用已有规则。扩展接收者也可以是非泛型视图目标。

```csharp
static ref T At<T>(Span<T> values, int index) => ref values[index];
static ref readonly T Peek<T>(ReadOnlySpan<T> values, int index) => ref values[index];

int[] values = [3, 7];
At(values, 0) = 5;
Span<int> writable = values;
ref readonly int saved = ref Peek(writable, 1);
```

元素仍是不变类型，不对不同数值元素寻找共同类型，不让 ReadOnlySpan 转为 Span。转换上下文只用于外层视图与可逐元素转换的元组，不递归进入用户泛型类型、委托、集合元素、迭代器或变体负载。ref／in／out 形参和静态方法组的委托签名保持精确匹配；不生成委托适配器。default、集合表达式、out var、未提供的可选值和目标返回类型不能单独提供缺失的类型参数。

## 候选选择与模板

每个重载候选独立推断，替换签名后继续检查约束和转换。扩展查找把上述按值视图转换纳入接收者形状匹配，仍保持原有命名空间层次；当前候选层失败后不回退外层。数值接收者转换不在此范围。

接收者转换与显式实参转换共同参与比较。精确类型优于转换；某个候选接收者更优、另一个候选普通实参更优时仍有歧义。转换等价后才应用既有非泛型优先、原始类型具体程度及其他并列规则。隐式 Deconstruct 只由接收者推断，输出类型不参与选择。

保持既有的目标转换排序：例如数组同时适用于 Span<T> 和 ReadOnlySpan<T> 时，按已有 Span 到 ReadOnlySpan 的单向转换关系选择 Span 目标。这不是完整 C# 14 重载规则。解析仍采用 C# 12 语法基线；测试中固定的 Microsoft.CodeAnalysis.CSharp 4.14.0 使用 Preview 比较共享的新增推断行为，不升级编译器依赖，也不承诺完整新版语义。

开放模板保留已选中的声明，具体化后不重新选择更具体的重载。只实例化选中方法，隐式和显式类型实参复用相同定义及类型身份对应的直接调用目标。

## 表示、安全与验证

推断只影响编译期绑定。视图转换复用既有数据指针与长度表示，调用和引用结果继续使用现有 HIR／LIR；不为本规则增加堆分配、装箱、运行时类型参数或适配器。实参及扩展接收者各求值一次，按源码顺序执行。

数组拥有者、切片、栈缓冲区及元素引用继续保留完整借用来源。来源替换、活跃只读借用期间写入、临时／局部存储逃逸仍拒绝；推断不赋予额外 Copy、可写或寿命权限。

SpanInferenceTests 覆盖实际固定版本 Roslyn 的共享值、独立 HIR 分配／释放计数、LLVM 生成、扩展及解构选择、约束／权限／寿命拒绝、直接目标去重，以及少量 Dev／Release 原生执行。[集合元素示例](../../examples/element-references/README.md)展示无需显式类型实参的栈缓冲区引用调用。实际批次和失败修正记录在[进度](../进度.md)，不据此推导 Rust 性能、内存或编译速度验收已完成。
