# RFC 0149：带来源契约的委托借用返回

状态：原型。在单指针无捕获委托中支持 Span、只读借用聚合与 ref／ref readonly 返回，复用接口的显式来源契约。

## 声明与转换

```csharp
using System;
using Sharpest.CompilerServices;

[return:BorrowedFrom("input")]
delegate ReadOnlySpan<T> View<T>(ReadOnlySpan<T> input) where T : unmanaged;

[return:BorrowedFrom("value")]
delegate ref int Reference(ref int value);
```

用户声明的普通／泛型委托可返回按值 Span／ReadOnlySpan、已有 readonly ref struct，或 ref／ref readonly 的受支持类型。形参和结果的既有类型能力、访问及泛型约束继续生效。视图句柄自身的 ref 返回及 in/ref/out 参数仍拒绝。

借用返回必须声明一次 return 目标的 BorrowedFrom，完整名称为 Sharpest.CompilerServices.BorrowedFrom／BorrowedFromAttribute；名称解析与接口契约一致。缺少时报 SHP3040。字符串字面量列出委托自己的形参名，允许 in/ref 输入或按值借用值；普通按值拥有／Copy 输入、out、scoped 输入、未知或重复名称、错误属性目标、重复属性及非法参数报 SHP3043。空参数列表承诺独立静态来源。来源名只参与编译期绑定，不构造运行时字符串，也不单独触发文本运行库装载。

方法组仍需 static、参数类型／模式、结果类型及返回模式完全一致，不生成转换适配器。目标方法形参可使用不同名称；泛型方法组仍只由目标形参证据推断，之后复用既有实例化。普通／static 无捕获 lambda 从目标继承结果和返回模式，也可显式写 ref／ref readonly 返回类型。捕获、实例方法组、多播与自然 lambda 类型不因此开放。

Func 没有声明来源的位置，继续拒绝借用结果；此类接口应使用具有 BorrowedFrom 的用户委托。普通／泛型委托的名义身份、Copy 指针、显式可空值及构造规则沿用 [RFC 0140](0140-noncapturing-delegates.md)和 [RFC 0141](0141-generic-delegates.md)。

## 来源与调用安全

每个 static／lambda 目标仍从函数体推断真实返回来源，必须是委托声明来源集合的子集，超出时报 SHP3044。固定字段路径是整个形参来源的合法细化，独立静态来源也是合法细化；委托调用方继续保守保护声明中的全部来源，不能因当前变量恰好保存某个函数而缩短契约。

检查覆盖已绑定函数体和方法组地址引用的目标。开放泛型实例可能只复用模板契约而没有独立 HIR 函数体，也必须接受来源检查；未调用外层模板不能隐藏不合法转换。原有接口契约继续使用同一验证路径。

调用复用普通借用返回的来源组合、最后使用和所有权检查。活跃结果阻止任一声明来源的冲突写入、移动、覆盖或集合失效；只读结果不能提供可写地址，拥有引用结果不能按值移出。局部数组、stackalloc、拥有值参数及临时存储不能通过回调逃逸。函数指针自身不拥有返回数据，也不延长数据寿命。

与普通调用一致，先求值并保存可调用指针，再按源码顺序求实参。后续实参即使修改原委托变量，本次借用视图或 ref 调用仍使用原先选中的目标；结果实际地址和静态来源锚点分别维护。

委托参数的 scoped 承诺由 [RFC 0258](0258-scoped-parameters.md) 保留；目标不能把声明中的 scoped 改为未限定输入，隐式 lambda 从目标继承标记，显式参数保留所需承诺。它不替代 BorrowedFrom，亦不能成为其中的返回来源。

## 内部表示与 ABI

委托仍为 Windows x64 的单个8字节非空 Copy 函数指针，不增加环境、包装分配、引用计数、动态来源表或运行时契约检查。LIR 沿用附带 Callable 的普通调用，在借用视图与 ref 返回路径同样保留可调用操作数；LLVM 直接使用现有结果表示与间接 call。

抽象签名的来源集合可比具体目标更宽，不能因此让调用方与目标采用不同参数布局。委托 Invoke 和所有取址目标统一禁用基于实际返回来源的 in 数组／List 分件及 in class 负载替代，传递原句柄位置。目标同时被直接调用时也采用相同内部签名；未取址普通方法继续保留已有优化。这个规则不引入转换包装器，且不承诺稳定的外部 C 回调 ABI。

## 验证边界

DelegateBorrowTests 用实际 C#、独立 HIR 及 Dev／Release 原生执行检查普通／泛型方法组、lambda、视图及引用结果、拥有引用、借用聚合、静态来源细化、函数指针容器／返回、可调用快照及禁止内联的间接转发。数组／List／class 的较宽契约目标会真实读取输入，以检查内部 ABI；负例覆盖契约、权限、临时来源、逃逸和未调用泛型中的非法转换。

[示例](../../examples/borrowed-delegates/README.md)可直接运行。[Rust 函数指针对照](../../benchmarks/delegates/README.md)保留 First／Tail／Apply 的禁止内联边界，检查完整结果和实际代码；长度表示、失败路径及入口指令差异分别报告。这里不新增长期计时、峰值内存、GC 对照或编译速度结论，实际批次与失败修正记录在[进度](../进度.md)。
