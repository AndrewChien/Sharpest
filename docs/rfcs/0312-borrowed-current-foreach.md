# RFC 0312：借用视图与聚合作为Current元素

状态：已实现同步foreach中按值返回的借用Current。扩展[RFC 0307](0307-pattern-foreach.md)至[RFC 0311](0311-borrowed-pattern-foreach.md)的枚举模式；对应根设计第6.2节的来源检查和第8.3节的静态枚举器。

## 结果与循环头

public可读实例Current可按值返回既有Span、ReadOnlySpan或受支持的借用ref struct。普通var头部直接使用结果类型；普通显式类型头部可按[RFC 0313](0313-foreach-value-conversions.md)进行已有cast转换，仍检查借用来源与寿命。readonly借用字段的Copy自动属性沿现有字段投影读取；不允许借助自动属性移出拥有字段。

~~~csharp
public readonly ReadOnlySpan<int> Current => data.Slice(start, length);

foreach (var window in chunks)
    foreach (int value in window)
        sum += value;
~~~

Current每轮仅求值一次，将返回的真实切片头或聚合值保存在迭代局部。按值视图不是ref句柄；ref／ref readonly foreach不能用于该按值Current，报SHP3017。ref Span、ref借用聚合返回及句柄引用参数仍未开放。原有Copy、拥有值及元素引用Current保持各自契约。

可写Span结果保留原有独占权限，可以通过迭代变量索引修改底层元素；迭代绑定本身仍不可重新赋值。ReadOnlySpan结果不能写入。借用聚合遵守已有固定只读借用字段、Copy状态及存储限制，不因此开放可写Span字段、拥有成员或堆容器存储。嵌套遍历借用窗口时，沿既有内建视图遍历处理，不改选动态接口入口。

## 来源、寿命与循环状态

复用普通getter调用、视图／聚合局部、来源推断和静态借用检查。每个结果携带getter已证明的全部来源，不能根据选中索引缩小保守保护范围。来源在任何结果、派生切片或其他借用仍活跃时不能被冲突修改、覆盖、移动或释放。

拥有枚举器的结果借用其实际数据，不能越过枚举器的寿命逃逸。借用ref struct枚举器分开检查可变物理头部和固定只读底层来源；外部输入仍有效时，来源于该输入的只读结果可在函数返回后继续使用，不因私有枚举器局部结束而错误拒绝。局部数组、按值拥有参数、栈数据和scoped输入均不能通过Current绕过原有逃逸限制。

MoveNext继续操作同一枚举器槽。每轮作用域覆盖Current和循环体，正常结束、continue、break和return沿既有借用结束与统一清理路径处理。可写结果的活跃独占借用不得与下一次可写MoveNext重叠；拥有class枚举器在使用完当前结果后运行一次Dispose并清理字段，返回的借用不成为这些字段的新拥有者。panic继续采用致命终止契约。

## 泛型与实现

泛型拥有者的视图结果保留实际元素类型。接口约束Current直接声明受支持的借用结果时，须按属性规则写BorrowedFrom来源契约；开放模板也检查，具体化保持原已选接口属性和来源承诺。借用类型仍不能作为普通泛型类型实参；本功能没有新增allows ref struct或动态接口值。

前端允许已有按值借用返回进入正常Current绑定。生成的普通HirDeclare／HirCall／HirWhile复用既有借用局部降低、来源候选、NLL检查、解释器及LLVM路径；没有新增IR指令、运行时借用表、接口分派、装箱、元素复制或遍历堆包装。用户选择拥有class或分配API时仍承担相应成本。

## 验证和范围

必要短验证覆盖C#共同值、可写／只读切片、借用聚合与自动属性、空／栈／静态来源、嵌套内建遍历、continue／break／return、外部输入结果返回、泛型拥有者及接口契约、非法修改与逃逸、单次Current求值和class释放顺序。一个release原生程序核对真实切片读取、可写元素修改及跨函数借用返回。资源模型核对输入分配与释放数量，不将这些计数冒充原生RSS测量。

示例见[window-pattern-foreach](../../examples/window-pattern-foreach/README.md)，实际批次与失败修正在[进度](../进度.md)。仅运行相关短检查；没有全仓回归、旧原生矩阵、历史回放、长性能校准或Rust计时。本功能通过不等于完整语言、独立借用安全评审或Rust性能／内存／编译速度验收。

通用枚举来源的List构造／AddRange、接口值枚举、异步、ref解构头部与struct释放钩子继续按原边界独立推进。
