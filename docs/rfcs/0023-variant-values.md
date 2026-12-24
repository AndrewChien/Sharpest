# RFC 0023：Option / Result 失败值与活动分支所有权

状态：当前子集已接通；完整语言与性能验收仍进行中。目标：Windows x64；源码使用 `.sp`。

## 语义与接口

内建 `Option<T>` 和 `Result<T,E>` 是按值存储的封闭分支类型，亦可拼写为 `Sharpest.Option<T>` / `Sharpest.Result<T,E>`。它们不代表用户泛型已完成。`T`、`E` 可为标量、非静态具名类型、拥有集合/迭代器和其他失败值；不允许 Span/ReadOnlySpan 借用负载。

```csharp
Option<Node> a = Option<Node>.Some(new() { Value=7 });
Option<Node> b = Option<Node>.None;
Result<Node,int> r = Result<Node,int>.Ok(a.Unwrap());
if (r.IsOk) { Node n=r.Unwrap(); return n.Value; }
return r.UnwrapErr();
```

- `Some(value)`、`Ok(value)`、`Err(error)` 只接收一个类型匹配的按值实参，消费拥有负载。每个值仅有一个活动分支。
- `None` 和 `default(Option<T>)` 表示无负载。Result 没有合法默认值；使用工厂显式选择分支。
- `IsSome/IsNone/IsOk/IsErr` 只读查询；不消费、不暴露负载地址。不能将查询属性作为位置写入或取 ref。
- `Unwrap()` 取得 Some/Ok，`UnwrapErr()` 取得 Err。拥有失败值整体移入操作，活动负载转交结果；源整体失效。Copy 失败值则复制。分支不匹配 panic，当前退出码 70、不展开栈。
- 所有可能负载均 Copy 时失败值才 Copy。拥有失败值作为原子的所有权位置；不把互斥分支当成两个同时有效字段。
- 支持字段、参数、返回、局部、条件分支、in/ref/out，以及现有数组/List/消费迭代。拥有元素仍遵守不能直接从连续存储移出的现有规则。
- 正常清理只释放活动负载；覆盖、out、部分字段移动、提前返回和临时丢弃遵守既有求值及清理顺序。in/readonly 不允许消费拥有失败值；ref/out 返回义务不变。

查询不建立分支细化证明，解包仍有动态分支检查，允许 LLVM 消除可证明冗余的检查。模式匹配、借用负载 API、`?` 传播、隐式转换、可恢复 OOM 与用户泛型分别扩展。

## 物理布局

`Option<唯一 class>` 使用一个可空指针：None=null，Some=原始非空对象指针，8 B/8 B 对齐，无包装堆对象。其他实例使用一个 i8 标签和对齐后的重叠 payload；两臂共享最大大小的存储，不采用 `{tag,T,E}` 双份负载。标签约定：0=无活动负载，1=Some/Ok，2=Err。Result 的 0 仅用于未初始化或移出槽位的物理清空，不能从安全源码读取为有效值。

union 采用匹配最大对齐的全宽 LLVM 标量（i8/i32/ptr）作为 carrier，必要时追加尾部字节；不得用含 i1 字段的臂类型运输其他臂的任意位表示；按最大负载大小向最大对齐取整。载体按位运输不说明非活动臂存在有效逻辑值；不对其附加 nonnull/noundef。构造先清空物理存储，再写标签和有效负载；后端核对实际 LLVM 大小、对齐和 payload 偏移。按值内嵌递归必须诊断；经由唯一 class 指针的递归允许。

本 RFC 的初始批次仅压缩唯一 class 的 Option；RFC 0024 已扩展 bool、结构体字段和嵌套分支的已证明编码，当前物理表示以 RFC 0024 为准。以下是初始批次的边界：该轮仅压缩唯一 class 的 Option。bool、拥有 struct、嵌套分支和 Result 的 niche 优化尚未承诺，因此不能声称所有实例与 Rust 等大。实际布局与 Rust 同任务输出、优化 IR、机器码分别记录，.NET 只作补充。

## 验证契约

独立 HIR 执行、原生 O0/O2、手写真实堆轨迹须覆盖两分支、负载转交/覆盖/丢弃、嵌套、不同大小对齐、字段、in/ref/out、集合和循环。负例覆盖未初始化、移后使用、冲突借用、只读消费、缺失分支、错误实参、视图负载和无限布局。错误解包须验证 panic。布局篡改须在优化前拒绝。Rust 为主要布局和代码生成对照，不用这些检查替代计时、进程内存或完整语言验收。
