# RFC 0315：List 静态用户枚举来源构造

状态：已实现 List 的静态用户枚举来源构造。扩展 [RFC 0291](0291-list-construction.md) 的构造入口，复用 [RFC 0307](0307-pattern-foreach.md) 至 [RFC 0312](0312-borrowed-current-foreach.md) 的枚举协议和 [RFC 0314](0314-pattern-collection-spreads.md) 已接通的私有循环表示；对应根设计第7节迁移契约与第8.3节集合。

## 来源与选择

~~~csharp
Numbers source = new() { Count = 3 };
List<int> values = new(collection: source) { 9 };
// source 的 Current 依次返回 1、2、3。
// 构造结束为 Count=3、Capacity=4；追加9后为4/4。
~~~

List 的单个构造实参除已有 int 容量和连续 Copy 来源外，也可使用静态用户枚举模式。支持普通及目标类型 new、collection:、返回、局部、赋值、成员初值和原有初始化器。实例 GetEnumerator 优先；扩展入口、可选／params 参数、借用枚举器、引用 Current、接口约束及泛型拥有者沿 foreach 既有规则静态绑定。不新增接口值、装箱或动态 IEnumerable 分派。

选择顺序保持现有用法：capacity: 明确选择容量；直接连续来源仍使用原精确复制路径；其他无名来源具有现成隐式 int 转换时优先按容量处理，其余按用户枚举模式绑定。collection: 明确请求来源协议，包括可见扩展支持的非连续标量；直接 string 仍须明确编码视图。无类型 default／new()、null 和错误参数修饰沿原诊断。

泛型体保存枚举构造的选择以及 GetEnumerator／MoveNext／Current 的既有契约。具体化后即使来源变为数组、string 或 int，也继续使用原模板已选枚举协议，避免改变元素数量、来源移动或容量行为；不会因新出现的具体形状重新选择构造含义。

## 元素与所有权

Current 必须与 List 元素具有既有严格元素身份，包括仅元组项名不同的情况；不进行构造专属数值拓宽、可空包装或用户元素转换。需要映射时可先使用 RFC 0314 的集合表达式展开。这样连续构造与用户枚举构造维持同一元素身份要求。

Current 每轮保存一次真实类型绑定，再转入私有 List。Copy 引用结果读值后添加，getter 返回的独立拥有结果可以移动进结果，不要求 Copy 或默认值。拥有引用 Current 只能借用读取，不能隐式克隆或消费进新容器。元组项名转换沿已有结构转换，不改变负载的移动和清理。

来源表达式只求值一次，每个成功的 MoveNext 对应一次 Current 和一次 Add。枚举器及临时来源在整个枚举结束后按既有作用域规则清理；class IDisposable 钩子恰好运行一次。已有变量作为实例或 this in 来源时保留所有权；按值扩展接收拥有来源时沿普通调用规则移动。结果中的拥有元素由结果负责正常清理，panic 仍为终止契约，不新增异常展开或回滚承诺。

## 容量、顺序与成本

未知长度来源从空 List 开始，使用原有 Add 增长策略，保留生成的备用容量；不额外缩容，也不提前第二遍枚举以求长度。当前增长从4开始，必要时沿既有倍增和溢出检查执行；这与集合表达式最终 Capacity==Count 的约定有明确区别。

构造枚举和资源清理完成后才执行后续集合 Add 初始化项，或 Capacity／下标对象初始化项。初始化器可以修改此前已经读完的来源，结果不延长来源借用。不能把后续项数量计入事先预留，也不能把 Capacity 设置或下标写入提到枚举之前。下标仍以 Count 检查，先求下标及右值再检查范围。

直接数组／List／视图来源继续按 RFC 0291 的有效长度一次精确预留并批量复制；其 Copy、元素类型和借用限制保持。未知长度枚举可能发生增长与重分配；空枚举不分配结果缓冲区，零大小元素保留逻辑数量及增长而不分配负载。用户拥有来源、class 枚举器和拥有 Current 仍有各自分配成本。当前没有长度提示优化，不以功能或分配计数证明 Rust 性能／内存目标。

## 实现与边界

绑定集中在 Frontend.ListConstruction，复用 BindPatternIteration、HirObjectInitialization 的语句操作及 HirListAdd。外层对象／集合初始化继续复用已有代码，源和枚举器的临时清理、嵌套外层拥有值保护及借用返回分析沿既有实现；不新增 HIR／LIR 指令、目标运行时或 List 布局。

借用值仍受原容器元素与逃逸约束限制，不能把本地结果缓冲区借用返回。数组的 List 元素、动态接口值、异步及struct释放钩子继续独立推进；消费OwnedIterator来源另见[RFC 0318](0318-consuming-collection-sources.md)；AddRange静态用户枚举来源另见 [RFC 0316](0316-pattern-list-add-range.md)，InsertRange静态用户枚举来源另见 [RFC 0317](0317-pattern-list-insert-range.md)。直接集合表达式构造实参仍沿已有 ReadOnlySpan 目标规则，未知长度用户来源的这种视图目标尚未开放；可先明确构建数组／List，或直接把用户枚举来源作为本构造实参。

短验证检查单次求值、容量与增长、普通及对象初始化顺序、拥有结果和借用反例、泛型来源／枚举器／Current、模板选择保持、元组身份及零大小元素；只安排一项限时优化原生执行。未扩大到旧原生矩阵、长性能校准或全仓回归。可运行示例见 [pattern-list-construction](../../examples/pattern-list-construction/README.md)，实际批次、失败修正与范围见[进度](../进度.md)。
