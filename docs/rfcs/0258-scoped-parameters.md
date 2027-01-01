# RFC 0258：scoped 参数与不逃逸承诺

状态：原型。落实根设计第6.1／6.5节及兼容矩阵的 scoped 参数目标，复用现有来源推断、所有权与直接原生调用。

## 声明和调用

```csharp
static int Read(scoped ReadOnlySpan<int> input) => input[0];
static void Set(scoped ref int value) { value = 7; }
static int Peek(scoped in int value = 7) => value;

static ReadOnlySpan<int> Select(
    scoped ReadOnlySpan<int> scratch, ReadOnlySpan<int> input) => input;
```

普通静态／实例／泛型／扩展方法、已有 class／struct 构造及 this 链、无捕获普通／泛型局部函数、用户／泛型委托、lambda 与匿名方法支持 scoped 参数。扩展接收者仍先写 this，例如 `this scoped in int value`。没有调用的声明及开放模板也检查。

按值 scoped 仅接受已有借用类型，即 Span／ReadOnlySpan 和只读借用聚合；不接受普通数值、拥有数组、string 或唯一 class 的按值形参。已有合法引用形参可写 scoped in／ref／out，scoped 必须位于引用修饰符之前，不能重复或与 params 组合。非法声明报告 SHP3069 或已有语法／形状诊断；不扩大 ref readonly 参数、借用句柄的 in/ref/out 或参数属性范围。out 形参沿已有禁止返回来源的规则，内部统一记录为 scoped；显式 scoped out 与普通 out 具有相同约束。

调用处不写 scoped，仍使用已有按值／in／ref／out 实参语法。具名实参、可选 in 默认值、params 固定前缀、接收者顺序、初始化和两阶段借用规则保持。scoped 不构成重载签名差异，不能仅靠它声明同签名重载。

## 来源与逃逸

scoped 参数仍可在函数内部读取、写入或重借用，具体权限由类型和 in/ref/out 决定；它不能成为本函数借用返回的来源。直接返回、局部别名、字段／元素投影、条件／switch、调用转发及泛型模板均接受同一来源检查。无法证明不逃逸时沿用 SHP3010。

限制针对借用寿命。复制 int 等 Copy 值并返回仍合法；从 scoped ref 拥有位置移出旧值、恢复该位置并返回独立拥有值，仍沿原有移动与正常返回恢复规则检查。scoped 不自动延长输入寿命，不放宽写权限、来源失效或活跃借用冲突。

返回可以依赖其他未限定输入，或已有独立静态视图。调用方的结果继续保护这些真实候选来源，不把 scoped 输入加入结果锚点；只用于调用期间的临时拥有输入仍按完整表达式清理。新来源规则不跳过实际参数求值或资源释放。

只读借用聚合的构造字段初始化逐项检查，scoped 输入不能被保存在返回的借用字段中。构造结果保守携带全部未限定借用输入的来源；若全部借用输入均被 scoped 排除，只有字段初始化独立通过来源检查时，结果才可使用静态来源。只排除标记而不检查字段会不安全，两项检查必须同时保留。

普通 borrowed 输入也有已有的来源推断；scoped 额外给出必须满足的不逃逸承诺，不能借实际函数体恰好未返回它而忽略声明契约。

## 接口、委托与匿名函数

接口或委托的 BorrowedFrom 不能列出 scoped 参数，报告 SHP3043。已有契约仍按声明的未限定输入及静态来源保护调用结果。接口实现或方法组目标必须满足契约中每一个 scoped 承诺；已有未限定契约可以接受提供更强 scoped 承诺的实现。标记不参与签名重载身份，但参与实现／转换兼容检查，不能绑定后丢失。

隐式形参 lambda 从目标继承 scoped；有明确形参类型的 lambda／匿名方法须保留目标要求的标记，也可声明更强的 scoped 承诺。绑定共同 lambda 体之前检查候选的来源约束是否一致，准备体和最终函数参数都保留标记，不能在重载探测或自然类型推断后把它丢掉。省略匿名方法参数列表时使用目标契约生成不可访问的内部形参。

自然 lambda／静态方法组使用现有合成委托保留 scoped。缓存与泛型定义匹配同时包含形参类型、模式、params／scoped 标记、结果及既有默认值；替换参数类型时保留这些约束。普通 out 与 scoped out 不产生不同身份。合成类型仍是单个非空 Copy 函数指针，不新增环境对象。

## 表示与范围

IsScoped 仅作为编译期形参信息保留。借用返回固定点推断不能从 scoped 参数产生来源，最终每条返回与借用字段初始化仍须完整检查。泛型具体化及接口签名投影复制标记，方法组与委托调用保留兼容契约。

复用现有 HIR／LIR、LLVM 参数表示、真实返回地址、loan 与 drop，不增加运行时寿命表、检查分支、包装函数或分配。原生导出仍受既有类型和参数模式限制，不增加 CLR scoped 元数据互操作承诺。

本 RFC 仅开放参数；局部 scoped 见 [RFC 0259](0259-scoped-locals.md)。UnscopedRef、ref 字段、一般可写 ref struct、ref 重新绑定、跨包借用元数据及完整 C# ref-safe-context／safe-context 规则仍未实现。现有 Sharpest in 对唯一对象负载的冻结和整体来源保护继续比 C# 引用别名规则更严格，不用 scoped 放松它们。

## 验证

固定 Roslyn4.14.0／C#12 执行共同语法作为值语义对照，检查解释结果、分配／释放与 LLVM。正例包含栈／临时输入、按值视图与借用聚合、in/ref/out、拥有值移出恢复、可选及 params 前缀、泛型、构造、接口、委托与自然函数类型。负例覆盖逃逸和丢失契约，关键逃逸断言具体诊断码，不能以任意其他错误冒充正确拒绝。

普通／scoped 借用读取的 LLVM 文本比较及自然委托布局检查用于核对编译期擦除；一个限时 Release 原生程序检查组合调用，不扩展旧原生矩阵。示例见 [scoped-parameters](../../examples/scoped-parameters/README.md)，实际批次与失败见[进度](../进度.md)。Rust 仍为性能、内存及最终机器码主对照，功能检查不替代这些目标的验收。
