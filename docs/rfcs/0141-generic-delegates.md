# RFC 0141：用户泛型委托与回调实参推断

状态：原型。在 [RFC 0140](0140-noncapturing-delegates.md) 的非空函数指针表示上增加名义泛型签名，不引入捕获环境或包装对象。

## 声明与约束

```csharp
delegate T Transform<T>(T value);
delegate TResult Convert<T, TResult>(T value);
delegate void Update<T>(ref T value);
delegate T Scalar<T>(T value) where T : unmanaged;
```

泛型委托可声明在顶层、命名空间或非泛型 class／struct 内，允许多个类型参数和既有 class／struct／unmanaged、静态接口约束。类型参数名称、约束重复和未知参数按普通泛型声明检查；`in T`／`out T` 变型标记、new()、参数间依赖约束、泛型拥有类型内声明仍未开放。这里的泛型参数变型标记与委托形参的 in／out 传递模式不同，后者继续支持。

非泛型 D 和不同元数的 D<T> 是不同声明。D<int> 的身份由声明与实际类型参数身份共同决定，同一次编译内重复构造共享一个符号／签名。不同方法的同名开放 T 不混为同一类型；不同委托声明即使签名一致也不能互转，不提供泛型变体或隐式适配器。

构造时执行既有类型实参检查；Span 等借用类型不能作为用户泛型委托的 T，拥有 class／struct 可以。委托是可复制函数指针，并不使 T 获得 Copy 或默认值。`where T : struct` 仍可能包含拥有资源；`unmanaged` 才提供现有复制与默认能力。内建 Func／Action 的既有按值 Span 形参特例保持。

声明签名在自己的类型参数环境绑定。委托约束在布局尚未齐备时形成，完成字段／接口收集后再次检查已构造类型，防止前向声明中的空字段外壳错误满足 unmanaged 等约束。递归的相同构造可共享身份，例如 `delegate Next<T> Next<T>(int depth)`；不断扩张的签名受 64 层新实例依赖、4096 个实例和既有 256 节点实参结构边界限制，诊断 SHP3039。

## 泛型调用推断

```csharp
static T Apply<T>(Transform<T> callback, T value) => callback(value);

Transform<int> identity = static item => item;
int first = Apply(identity, 7);
int second = Apply(static item => item, 7);
```

普通／实例／扩展泛型调用可以从已有用户委托、Func 或 Action 实参的实际类型参数递归推断，包含嵌套数组、容器和可空形状。匹配必须来自同一名义委托声明；Func 与 Action、Func 与用户委托、两个同签名用户委托不能因形状相似而混合推断。多个实参给出冲突推断时报告 SHP3038。

需要目标类型的 lambda／方法组延后建立实际函数；已有类型实参先提供推断依据，lambda 还可按 [RFC 0192](0192-lambda-generic-inference.md) 从显式签名及共同输入下的自然结果补足缺失参数，完成推断和约束检查后再按具体委托签名绑定回调。回调出现在源码前方或以具名形式换序不改变这个规则，也不改变实际运行时的源码求值顺序。泛型方法组支持显式类型实参，例如 `Identity<int>`，也可按 [RFC 0144](0144-method-group-inference.md) 从已确定的目标委托形参类型推断自己的方法类型实参；其返回类型可按 [RFC 0193](0193-method-group-output-inference.md) 继续补足外层泛型的结果参数，但不能反推尚无类型依据的外层输入形参。

lambda 的显式形参／返回签名和已确定共同输入下的表达式体／块体结果可提供方法类型参数依据，具体范围见 RFC 0192；不借外层调用结果的目标类型补足推断。例如缺少其他类型依据的 `Apply(x => x)` 仍需要显式泛型实参或先声明委托值。推断失败不会猜测拥有性或只检查当前某个具体调用。

## 安全与代码生成

泛型委托的按值／in 可选形参按 [RFC 0150](0150-delegate-optional-arguments.md) 在声明类型参数环境检查，default(T) 与可空空值随实际类型具体化；省略实参不补足泛型方法推断，也不改变目标方法必须具有完整签名的规则。

所有开放方法／类型模板仍先检查；未调用的 `Map<T>` 回调体若重复移动不受约束的 T，必须拒绝。泛型 lambda 不允许捕获外部 T 值。构造后的按值参数移动、拥有返回、in／ref／out、目标快照与具名求值顺序均沿用 RFC 0140；借用结果来源另按 [RFC 0149](0149-delegate-borrowed-results.md) 显式声明并检查，捕获环境和多播没有扩展。

具体化只确定签名和实际 static 函数。普通 D<T> 在 Windows x64 仍为 8 字节非空 Copy 指针，D<T>? 为同宽度的显式可空值，普通 null／default 保持拒绝。回调指针不包含泛型字典或环境地址，函数体复用已有泛型实例化与间接调用降低，不增加委托包装分配或调用适配层。

## 验证边界

专项短测试检查 C# 共享结果、HIR 资源计数、用户／内建推断、延后目标绑定、前向约束、递归签名、名义区别、同名开放参数、未使用模板安全和原生 dev／release 调用。可空差分只在测试侧将 Sharpest 的 HasValue 查询转换为 C# 可空引用检查，不声称两种可空语义相同。

可运行[示例](../../examples/generic-delegates/README.md)与 [Rust 函数指针对照](../../benchmarks/delegates/README.md)覆盖实际具体化产物；后者保留真正的间接尾调用以避免全量常量折叠掩盖表示开销。没有扩大到完整语言回归或长期计时；实际范围与修正见[进度](../进度.md)，不能用局部指令一致代替整体性能、峰值内存或编译速度验收。
