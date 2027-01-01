# RFC 0259：scoped 局部变量

状态：原型。落实根设计第6.1／6.2／6.5节的局部借用边界，建立在 RFC 0012 的引用局部、已有视图／只读借用聚合和 RFC 0258 的来源限制之上。

## 声明与使用

```csharp
int value = 3;
scoped ref int alias = ref value;
alias += 4;

scoped Span<int> buffer = stackalloc int[] { 7 };
scoped ReadOnlySpan<int> view = buffer;
scoped var copy = view;
scoped ref readonly var first = ref view[0];
```

支持已有声明语句及 for 初始化声明中的 scoped ref／ref readonly 局部，包括已有单变量 ref var 推断；按值 scoped 支持已有 Span／ReadOnlySpan 和 readonly ref struct 借用聚合，可在推断出这些类型时使用 scoped var。显式按值类型可声明多个变量，各自保留限定。普通数值、拥有数组、class 或普通 struct 的按值局部不能使用 scoped，报告 SHP3069；引用局部仍可指向已有合法的拥有位置。

限定适用于当前受支持的普通方法、构造、泛型体、局部函数、lambda 与匿名方法内部声明。保留声明的真实语法节点和位置，不通过重写源码或把 scoped 识别为普通类型名来实现。

## 来源、逃逸与权限

scoped 局部可在作用域内读写、传参、再借用和复制借用句柄，实际权限仍由类型及 ref／readonly 决定。它及其派生借用不能成为本函数借用返回的来源，即使原始输入或静态视图本来允许返回。限制沿普通别名、字段／元素投影、切片、条件／switch 和调用转发传递，违反时报告 SHP3010。把局部借用传入构造后返回聚合，或保存在构造结果的借用字段中，也必须通过同一来源检查。

限定针对借用，不禁止读取 Copy 值并返回，也不禁止按已有规则从可写引用移出独立拥有值后恢复原位置。最后一次使用后可重新访问原来源；限定不把底层 loan 延长到整个词法块。for 初始化声明的名字只在循环作用域可见。

仍可从独立表达式返回原始的未限定输入。例如，读取 scoped 局部的 Copy 内容后直接 return 原始输入，不会把局部限定扩散到输入本身。分支中的每个候选均需合法；不能用一个合法来源掩盖另一条 scoped 逃逸路径。

## 表示与边界

声明绑定解包 Roslyn ScopedTypeSyntax，在已有 VariableSymbol.IsScoped 上保留限定。BorrowReturns 在展开局部别名前检查该标记，因此现有来源固定点、每条返回和借用字段初始化检查可以共同执行限制。没有新增运行时存储、寿命表、检查分支、包装、分配或复制，引用仍指向原位置，视图仍使用现有句柄。

本 RFC 不扩大可重新赋值的借用句柄、ref 重新绑定、ref 借用句柄局部、一般可写 ref struct、ref 字段、UnscopedRef 或完整 C# ref-safe-context／safe-context 规则。借用值局部仍必须在声明处初始化，临时拥有者不能借此延长到完整表达式以外，readonly／所有权／借用冲突继续拒绝。Sharpest 对唯一对象负载与整体来源的保护仍可能比 C# 更严格。

当前借用局部不能重新绑定到外层位置，捕获借用及借用堆存储也未开放；这些限制不能因 scoped 放宽。未来开放这些存储路径时，必须补充词法作用域间的逃逸检查，不能只保留函数返回检查。

## 验证

固定 C#12／Roslyn4.14.0 作为共同语法和值语义对照，检查解释结果、分配／释放与 LLVM。覆盖显式／推断类型、栈视图、泛型、构造、局部函数、lambda、for 初始化、真实引用调用和非词法借用；非法声明、冲突和关键逃逸断言具体诊断码。

同一合法程序去除局部 scoped 后的 LLVM 文本比较用于核对本例的编译期擦除，一个限时 Release 原生组合用例检查实际地址、stackalloc 视图和泛型读取。它们不替代 Rust 性能、内存或最终机器码的总体验收。实际批次见[进度](../进度.md)，可运行示例见 [scoped-locals](../../examples/scoped-locals/README.md)。
