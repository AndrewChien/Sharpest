# RFC 0263：Comparison 委托与 Copy 元素排序

状态：原型。扩展 RFC 0262 的原地排序，推进根设计第5.5／8.3节用户数据处理及集合原语。

## 接口与比较规则

```csharp
struct Row { public int Key; public int Tag; }
static int Descending(Row x, Row y) => x.Key < y.Key ? 1 : x.Key > y.Key ? -1 : 0;

Span<Row> rows = stackalloc Row[] { new() { Key = 1 }, new() { Key = 3 } };
Comparison<Row> order = Descending;
rows.Sort(comparison: order);
List<Row> list = new() { new() { Key = 1 }, new() { Key = 3 } };
list.Sort(order);
```

新增内建名义委托 `System.Comparison<T>`，签名为 `int Invoke(T x, T y)`；同已有无捕获委托一样用一个函数地址表示，不分配环境。支持 static 方法组、无捕获 lambda／匿名方法、同类型复制、构造、字段／容器存储、函数参数／返回及泛型替换。它与 Predicate<T>、Converter<T,...>、Func<T,T,int> 保持不同委托身份，不能仅凭签名隐式互换。

新增 `Span<T>.Sort(Comparison<T> comparison)` 和 `List<T>.Sort(Comparison<T> comparison)`，支持 `comparison:` 具名实参、已有目标类型的 lambda／方法组绑定。元素必须为非借用 Copy 值，除既有标量外可使用 Copy struct／只读记录／元组、枚举、可空值及零大小结构体；拥有型 class／struct／string／数组与借用值仍拒绝。比较器按值接收两份元素快照，修改形参不修改容器中元素。

比较器返回负数表示 x 在 y 前，零表示等价，正数表示 x 在 y 后；接受整个 int 值域，不假定结果为 -1／0／1。调用者负责提供一致且可传递的顺序；比较器违反顺序契约时不保证排序结果，但分区扫描仍检查范围，深度回退和较小分区递归仍限制算法控制结构。比较次数、调用顺序及相等元素相对次序不作兼容承诺。

Sort 返回 void，原地修改当前视图或 List 的 Count 前缀，Count／Capacity 不变，保留完整元素及其出现次数。自定义浮点顺序完全由回调决定，可将 NaN 排在末尾；搬移保留 NaN／正负零位模式。无参数默认排序范围继续按 RFC 0262，不因增加回调而将一般 Copy 类型默认可比较。

结构体 IComparer<T> 的静态分派 Sort(comparer) 另见 [RFC 0265](0265-comparer-sort.md)。List 的 IComparer 范围形式另见 [RFC 0272](0272-list-sort-ranges.md)，不接收 Comparison<T>。Array.Sort 的单数组入口另见 [RFC 0275](0275-array-sort.md)。当前仍不开放接口对象／装箱／动态分派、自定义捕获环境、Comparison 范围重载、静态 MemoryExtensions 调用及本 RFC 实例形式的显式方法泛型实参。`Comparison<T>` 是已有受限委托机制的扩展，不能将当前无 null 的函数地址模型解释为完整 CLR 委托兼容。拥有型元素未来需要独立的借用比较协议，不能按值复制来绕过所有权。

## 求值、借用与资源

先求接收者，再求比较器实参，各求一次。即使容器为空或只有一个元素，也必须求比较器表达式，但不调用比较器。List 使用两阶段独占预留，使实参可共享读取 Count 等信息；实参不能移动、替换或可写修改来源。激活独占权限后建立内部 Count 视图，直到排序结束才释放。Span 沿现有可写视图 loan 保护来源，活跃共享／独占冲突仍拒绝。

回调沿已有无捕获规则，不能捕获排序源；不会获得容器借用或元素地址。排序期间来源保持有效，回调只取得 Copy 参数。比较器可以分配自己的临时值、调用已有 I/O 或进入 panic，这些效果不能被删除；正常返回的临时拥有值沿既有清理释放。排序本身不新增堆分配，回调自身分配单独计数，不承诺回调无分配。

HirSort 增加可选 Comparison 子表达式，BorrowReturns 遍历它；LirSpanSort 增加可选 Operand 并进入 Inputs，确定赋值读取该值，来源仍保持真实写入 Place。Lowering 在来源 loan 中快照比较器后才排序。内建委托缓存、名义身份和泛型替换均保留 IsComparison 身份，避免与其他单类型实参的内建委托混淆。

## 解释器与 LLVM

复用 RFC 0262 的 introsort：小区间插入排序、三数取中有界分区、递归较小分区、深度受限堆排序回退。比较器执行成本之外，最坏比较次数 O(n log n)、辅助栈 O(log n)，无排序临时堆数组。解释器通过真实委托调用执行回调，不把回调替换成宿主比较器。

LLVM 沿同一个算法模板，在各 helper 之间显式传递比较器函数指针；比较 helper 调用实际函数地址并判断结果是否小于零。默认标量路径保留既有比较身份，自定义路径按元素 LLVM 表示独立生成；bool 存储 i8 与回调 i1 参数间显式转换。Copy 聚合以完整 LLVM 值传参和搬移，三数取中及堆排序选择先选地址再读取完整聚合，避免对 struct 使用非法 select。零大小元素保留必要的比较器调用，不以“没有字节”删除回调效果。

默认路径的只访问参数内存标记保持；自定义 helper 不附加 memory(none) 或 memory(argmem: readwrite)，因为回调可以产生其他效果。仍不添加 noalias，不把排序指针传给回调，保留有界索引与 align 1。回调函数地址可由 LLVM 在可见场景优化，但当前不作总能直接调用、内联或零间接调用成本的承诺。panic 沿现有失败退出，不实现 CLR 异常包装或恢复；进程终止路径不承诺完成排序。

## 验证与边界

固定 C#12／Roslyn4.14.0 用于共同语义，另核对解释器资源、LLVM helper 效果标记与原生执行。覆盖名义委托身份、签名／捕获拒绝、实参顺序和空／单元素、源失效、Copy 参数快照、结构体／宽结构体／记录／元组／枚举／可空／bool／零大小值、自定义浮点 NaN／零位模式和 List 有效前缀。

仅运行直接相关短检查。原生组合覆盖插入阈值及分区边界、运行时选择的比较器和正常资源语义；保护页使用测试专用 IR 入口调用结构体 Span 的同一内部方法，另以零深度直接执行堆排序回退。正式 C ABI 仍不开放结构体 Span 导出。独立短原生检查确认结果未被使用时回调 panic 仍执行，不启动完整回归、旧原生矩阵或长性能校准。

批次与失败记录见[进度](../进度.md)，示例见 [comparison-sort](../../examples/comparison-sort/README.md)。Rust 仍为性能／内存／机器码主对照；共同语义与短正确性检查不构成整体性能或相对 GC 速度验收。
