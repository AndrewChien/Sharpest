# RFC 0140：无捕获单播委托

状态：原型。使用 C# 的委托声明、方法组与 lambda 语法，先接通没有环境对象的可调用值。

## 类型与表示

```csharp
delegate int Transform(int value);
delegate void Update(ref int value);

Transform transform = static value => value + 3;
Update update = (ref int value) => value++;
```

普通委托是 Copy、非空、签名固定的函数指针。当前 Windows x64 大小／对齐均为 8 字节，不含对象头、环境指针、引用计数或包装分配。`default(D)`、普通 D 的 null、未初始化读取及未填充的 D 数组拒绝；可复制已有委托，也可使用 `new D(method)`、`new D(lambda)` 或同类型委托构造。不同委托声明即使签名一致也不隐式互转。

`D?` 使用显式可空值契约，零指针表示空，布局仍为 8 字节。支持既有 HasValue、Value、?? 和可空控制流；读取空 Value 沿用 panic70。**这与 C# 的可空委托引用注解不同**：迁移时需要显式检查／提取负载。D 不提供相等性、多播操作或 GetInvocationList；可空值的空性查询沿用既有规则。

用户委托可声明在顶层、命名空间或非泛型 class／struct 内；支持 public／internal／private 及既有访问检查。用户泛型委托与回调推断见 [RFC 0141](0141-generic-delegates.md)；委托按值／in 可选参数按 [RFC 0150](0150-delegate-optional-arguments.md) 在调用处展开。params 数组及调用处静态契约见 [RFC 0257](0257-parameter-arrays.md)；泛型拥有类型内声明及一般属性尚未开放；借用返回的 BorrowedFrom 属性由 [RFC 0149](0149-delegate-borrowed-results.md) 定义。内建 `System.Func`／`Func` 接受 1 至 17 个类型实参，`System.Action`／`Action` 接受 0 至 16 个类型实参，并参与既有泛型替换。按实际类型身份缓存构造类型，不通过类型名称混合同名开放参数。

## 方法组与 lambda

方法组仅转换签名完全相同的static方法或[无捕获局部函数](0203-noncapturing-local-functions.md)，形参类型、in／ref／out 模式及结果类型／返回方式必须一致；没有变体转换、转换适配器或实例接收者捕获。泛型 static 方法组支持显式类型实参，例如 `Identity<int>`，也可按 [RFC 0144](0144-method-group-inference.md) 从目标委托形参类型推断，并复用既有实例化检查；不从目标返回类型补足缺失推断。重载解析仍遵守当前原型边界。

普通及static lambda可在明确委托目标下使用隐式／显式形参、表达式体和块体；局部var直接初始化另可按 [RFC 0195](0195-natural-lambda-locals.md) 推断现有Func／Action。void 表达式体必须是合法语句表达式；可显式写 in／ref／out 形参。显式返回类型可按 [RFC 0190](0190-explicit-lambda-arguments.md) 参与多个候选的签名筛选，选定目标后才绑定函数体。局部var直接静态方法组的自然类型另见 [RFC 0196](0196-natural-method-group-locals.md)。没有输入类型的var f = x => ...仍不能推断；匿名方法delegate { ... }按 [RFC 0200](0200-anonymous-methods.md) 接入共享绑定；一般自然函数类型联合推断和async仍未开放。

lambda 降低成普通静态函数。绑定保留外部词法名称以检查遮蔽，可读取可见局部const的编译期值，但禁止读取、写入、借用或调用外部普通局部／参数；也不提供外部 this 或隐式实例字段。即使捕获值是 Copy，也不悄悄复制到环境对象。内层 lambda 同样不能捕获外层 lambda 参数；无捕获的嵌套 lambda 可以返回或保存。普通匿名函数可调用词法范围内的无捕获普通局部函数，显式static匿名函数只能引用其静态边界内的普通局部函数；边界外目标即使没有捕获也拒绝，nameof名称查询除外。需要状态时通过普通显式参数传入；捕获闭包仍待独立生命周期与环境布局契约。

## 调用、所有权与 ABI

支持 `callback(args)`、`callback.Invoke(args)`，以及字段、getter、数组／List 元素、返回值和括号表达式中的委托调用。先将可调用值求值一次并保存，再按源码顺序求值实参；后项修改原委托变量，不影响本次已选函数。具名实参采用委托声明的形参名称，Func／Action 使用 arg1、arg2 等名称，调用中显式 ref／out 与正常方法一致。

调用复用普通方法的类型检查、确定赋值、按值移动和借用检查：拥有实参按值转移，in 只读借用、ref 独占借用、out 初始化调用者位置；重叠独占实参拒绝。按值 Span／ReadOnlySpan 参数支持既有视图借用。按值结果可以拥有对象或其他资源，返回后仍由唯一拥有者释放。

用户委托可按 [RFC 0149](0149-delegate-borrowed-results.md) 声明显式来源契约并返回 ref／ref readonly、Span 或只读借用聚合。静态目标和 lambda 的实际来源必须符合声明，调用方保护全部声明来源；Func 的借用结果和视图句柄自身的 in／ref／out 参数仍拒绝。不能通过回调掩盖借用来源或延长栈视图寿命。

HIR 使用函数地址和附带 Callable 的普通调用；LIR 先加载函数指针再降低参数。LLVM 使用 ptr 和间接 call，目标已知时可由正常优化内联或直接调用。间接调用的返回表示、拥有 out 按值返回、变体 sret 和视图参数均按签名采用既有内部 ABI，与实际 static 目标一致。函数地址不是裸 C 回调互操作接口，也不承诺跨编译单元稳定 ABI。

## 验证边界

短测试用独立 HIR 执行与 C# 共享语义差分检查结果，并对显式可空值语法作测试侧转换。dev／release 原生用例覆盖回调求值快照、具名顺序、拥有返回／out、in／ref、嵌套与泛型 lambda、集合及 getter。原生堆观察核对创建、只读回调和消费组合只分配／释放一次拥有负载，不产生委托包装分配。

可运行[示例](../../examples/delegates/README.md)与 [Rust 函数指针对照](../../benchmarks/delegates/README.md)保留实际原生结果和代码生成边界。这里没有运行吞吐、峰值内存或编译速度校准；局部代码一致不代表总体性能与内存目标完成。失败、修正与实际验证范围记录在[进度](../进度.md)。
