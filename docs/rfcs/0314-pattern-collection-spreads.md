# RFC 0314：集合表达式的静态用户枚举展开

状态：已实现数组和 List 目标的用户枚举展开。沿用根设计第7节的迁移契约与第8.3节静态枚举模式；扩展 [RFC 0135](0135-collection-expressions.md)，复用 [RFC 0307](0307-pattern-foreach.md) 至 [RFC 0312](0312-borrowed-current-foreach.md) 的成员选择、借用和清理规则。

## 类型与入口

~~~csharp
struct Numbers
{
    public int Count;
    public Cursor GetEnumerator() => new Cursor { Count = Count };
}

struct Cursor
{
    public int Count;
    int next;
    public bool MoveNext() { next++; return next <= Count; }
    public readonly int Current => next;
}

int[] array = [0, ..new Numbers { Count = 3 }, 9];
List<int> list = [..new Numbers { Count = 3 }];
~~~

目标仍须明确为数组或内建 List。可用于局部、赋值、返回、参数、成员初值及已有目标类型分支。集合表达式没有自然类型，不增加通过枚举元素推断通用方法类型参数的能力。

非连续命名来源和受约束类型参数复用 foreach 的 public GetEnumerator／MoveNext／Current 协议。支持实例入口、按值或 this in 扩展入口、借用 ref struct 枚举器、引用 Current 和接口约束的静态具体化。GetEnumerator 的结果形状、可见性、实例优先、扩展重载、可选／params 参数及借用来源均沿既有契约。直接数组、List 和视图继续优先使用连续展开；开放泛型已选择的扩展入口在具体化后保持，即使实参最终是数组、string 或标量，也不重选协议。

重载实参适用性按真实 Current 类型及目标元素的已有隐式转换判断，不能仅因存在 GetEnumerator 就接受所有候选，也不能根据目标元素倒推另一个枚举器。泛型体保存来源、MoveNext、Current 和元素转换的独立选择位置。

## 求值、转换与所有权

含用户枚举的集合表达式从左到右执行普通项和展开项：到达用户展开时，来源只求值一次，取得一个枚举器；每次 MoveNext 为 true 后读取一次 Current，再执行一次已有隐式元素转换并追加结果。枚举结束和枚举器清理完成后才执行下一项。无须第二遍枚举，也不预读 Current。普通 foreach 显式变量的 cast 规则不用于这里；例如 int Current 不能因目标为 byte 而自动窄化。

Current 先保存为其真实类型的私有绑定。Copy 引用结果读值后转换；借用拥有元素只能通过允许共享借用的操作读取，例如 in 用户转换，不能隐式移动进结果。getter 创建的独立拥有结果可以直接转交给数组／List，或被按值隐式转换消费；不加入克隆、引用计数或装箱。借用值仍受原容器元素与逃逸约束限制。

普通作用域清理负责每轮仍持有的资源、枚举器和临时来源。class 枚举器的 IDisposable 钩子恰好运行一次；转交给结果的拥有元素在结果释放时按既有容器顺序清理。沿当前 panic 终止契约，不新增异常展开保证。

混合表达式中的连续来源仍只接受 Copy 元素和已有相同／数值拓宽转换。同类型内容使用 AddRange 批量复制，拓宽逐元素追加；即使已经复制，先前连续来源的只读借用仍保留到集合初始化结束，维持 RFC 0135 对后项修改的保守限制。临时连续拥有来源保存在私有局部，数组以及直接视图／切片／字段／索引路径上的临时根在本次初始化结束后清理。任意借用返回调用产生的临时来源仍须满足已有稳定来源检查，不为私有构建器绕过该限制。

## 存储与成本

仅包含普通项和连续展开的表达式仍使用 RFC 0135／[RFC 0137](0137-collection-bulk-copy.md) 的精确长度路径，不增加私有构建器。

存在用户枚举展开时，长度未知，使用一个私有 List 缓冲区按既有增长策略收集。混合普通项、连续项及用户枚举项都进入同一缓冲区。每次 Add／AddRange 沿已有长度溢出检查和分配失败契约；不承诺在开始枚举前知道最终长度，也不承诺一次预留。资源成本包括增长和可能的最终缩容。

- List 目标完成后精确设置 Capacity = Count，维持集合表达式的既有容量约定。
- 数组目标通过已有 IntoArray 消费缓冲区并转交所有权；容量不匹配时复用重分配缩容，避免额外创建中间数组并逐元素复制。
- 空且未发生增长的结果不分配缓冲区；零大小元素沿已有 List／数组表示处理。

不存在额外托管运行时、接口分派表或编译器要求的逐元素堆包装。用户自己的 class 来源、枚举器、Current 或转换仍有其正常分配成本。当前原型未采用长度提示或专门化预留，不据此声明达到 Rust 的性能或内存目标。

## 表示与限制

前端把模式遍历绑定抽为 foreach 和展开共用的路径，使用真实 SpreadElementSyntax 保存成员选择。私有构建器复用 HirObjectInitialization，其操作允许普通语句，从而容纳声明和循环；原有初始化表达式通过兼容构造函数包装。LIR 在内部语句结束表达式前隔离外层临时拥有者，借用返回扫描同时访问内部语句，避免嵌套集合误释放外层结果或隐藏来源。

内建OwnedIterator的显式消费展开与已知剩余长度预留另见[RFC 0318](0318-consuming-collection-sources.md)。未知长度的用户展开暂不接受 Span／ReadOnlySpan 目标，明确报告 SHP3056，不隐式回退到堆存储。直接 UTF-8 string 展开仍报告 SHP3024，需要明确编码选择。List静态用户枚举构造另见 [RFC 0315](0315-pattern-list-construction.md)；AddRange静态用户枚举来源另见 [RFC 0316](0316-pattern-list-add-range.md)，InsertRange静态用户枚举来源另见 [RFC 0317](0317-pattern-list-insert-range.md)；动态接口值、异步枚举、用户 CollectionBuilder 及struct释放钩子继续独立推进。

短验证覆盖值、顺序、一次求值、精确容量、元素转换、拥有转交、借用反例、泛型与扩展选择保持、嵌套初始化及临时连续来源。只安排一项限时优化原生执行，不扩展旧原生矩阵、长性能校准或全仓回归。实际批次与失败修正写入[进度](../进度.md)，可运行输入见 [pattern-collection-spreads](../../examples/pattern-collection-spreads/README.md)。
