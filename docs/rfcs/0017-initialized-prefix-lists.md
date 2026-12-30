# RFC 0017：拥有集合的逐项构造、扩容与有效前缀

日期：2026-12-24。状态：本文列出的内建 `List<T>` 基础子集已实现；完整集合、用户泛型和正式健全性评审仍待完成。对应根设计第 5.4–5.5、6.6–6.7、8.3–8.5 节，依赖 RFC 0008–0016。

## 选择与范围

运行时长度的拥有元素不能通过 `new Leaf[n]` 暴露未初始化元素。本轮直接建设设计中已经规划的 `List<T>`，让程序以熟悉的 C# 写法逐项加入有效值，并把正常错误返回作为构造未完成时的退出路径。无需新增一个随后被集合替代的专用构造器，也不提前依赖尚未实现的 lambda、delegate 或 Result。

```csharp
List<Leaf> values=new(capacity);
for(int i=0;i<capacity;i++)
{
    if(i==stop) return values.Count;
    values.Add(Make(i));
}
```

支持 `List<T>` / `System.Collections.Generic.List<T>`、空构造、指定 int 容量、Add、只读 Count/Capacity、索引、整体移动/覆盖、拥有字段、按值参数/返回及 in/ref。元素为 int/bool 或非静态 class/struct；含拥有字段的 struct 直接内嵌。List 自身是不可隐式复制的拥有值，没有额外集合对象、对象头、引用计数或运行时借用表。泛型拼写目前由内建类型处理，不表示用户泛型、BCL 二进制兼容或完整命名空间解析已经实现。

集合初始化器由 [RFC 0105](0105-list-initializers.md) 扩展，保持逐项 Add 和有效前缀契约。Capacity 写入、Remove、ToArray 复制、集合视图以及直接嵌套连续存储元素留待后续。显式容量预留由 [RFC 0093](0093-list-capacity.md) 的 EnsureCapacity 扩展，不增加 Reserve 别名；[RFC 0094](0094-list-clear.md) 接通 Clear，释放有效前缀并保留容量供重用。普通 named 元素可含集合字段，支持递归树。`ToArray()` 不能在将来被暗中赋予消费而非 C# 克隆/复制语义。没有实现的操作应诊断，不回退到托管 BCL。

## 表示与不变量

Windows x64 当前句柄为 `{ ptr data, i32 count, i32 capacity }`，大小 16 B、align 8、偏移 0/8/12。Count/Capacity 保持 `0 <= count <= capacity <= int.MaxValue`。容量零不分配；指定正容量请求恰好 `capacity * stride` 字节，Count 初始为零。未加入的槽位没有有效 T，不能索引、借用或执行 drop。

List 缓冲区调用明确标为未初始化分配的 allocator wrapper，底层使用 HeapAlloc(flags=0)；不沿用数组默认值所需的零初始化。普通对象/默认初始化数组继续使用既有零初始化分配契约。两个 wrapper 共享匹配的分配器家族和释放函数，未初始化内存标记不能用于数组默认值或对象字段。

索引仅与 Count 比较。负容量、越界、超出元素数上限与分配失败沿用 panic 终止约定；目前不提供异常展开或可恢复 OOM。负 int 经无符号比较同样越界。

## Add、求值顺序与扩容

接收者只求值一次，先保留其位置，再按源码求值元素实参，最后激活独占借用并添加。`a.Add(Make(a.Count))` 和读取已结束的快照合法；实参期间移动接收者、通过 ref 改写接收者、嵌套扩容或破坏已保留元素地址均拒绝。in 来源不能 Add。

Add 按值消费非 Copy 元素。已有值不能进入两个槽位，也不能从普通索引按值移出拥有元素/拥有字段；替换协议沿用 RFC 0016。已加入元素始终有效，正常返回的 ref 函数必须恢复完整输入。

当 Count 等于 Capacity 时，新容量为零容量的 4，其他情况下为容量的两倍，并在 int.MaxValue 饱和；已经达到 int.MaxValue 时终止。该增长序列是当前明确可观察的策略，不承诺未来优化永远采用相同系数。RFC 0020 随后将扩容接通为重分配：零容量首次分配，非空缓冲区保留有效前缀并安装 allocator 返回的地址，不 drop 已转移元素，随后写入新元素并增加 Count。正常退出时按下标递增递归 drop Count 项，最后释放缓冲区一次。

最初扩容采用分配/复制/释放，历史批次保留其新旧缓冲区同时存活的成本。RFC 0020 已改用 HeapReAlloc，移除集合独占使用的显式 memcpy 及其本机符号；分配器内部仍可能搬迁、复制和产生暂时峰值，不能据此认定完整内存下降。

## 借用与内部调用

所有元素保守映射整个集合的权限。活跃元素引用阻止 Add、整体移动/覆盖以及其他冲突访问，即使已知还有剩余容量也不例外；最后一次引用使用后可恢复权限。不提前开放跨区间不相交推断。

内部 `in List<T>` 若不从此输入返回借用，传递数据指针、Count 和 Capacity 三个部分，callee 在优化前重建临时聚合，供已有 LIR 位置协议使用。优化器可消除未使用部分与局部句柄。若返回输入句柄的借用，继续传调用者句柄位置，不能返回本地重建槽。这里不改变对外 C ABI。

## 独立验证与验收边界

HIR 执行器独立维护缓冲区身份、容量、Count 和资源事件；重分配保持逻辑缓冲区身份，分别记录初次分配、大小调整和最终释放，清理只遍历 Count 项；资源计数字段定义见 RFC 0020。原生资源观察核对分配身份、字节数、事件顺序、累计与峰值 payload。未初始化缓冲区在观察模式填入 0xA5，验证清理不依赖备用区域恰好为零；观察模式会保留原本允许消除的分配，因此不作速度证据。

共用程序覆盖运行时前缀、正常提前返回、增长、标量/Copy struct/拥有 class/内嵌拥有 struct、字段/递归树、参数返回、替换、自移动与循环退出；另有借用失效、地址保留、只读、未恢复 ref 输入、越界和布局反例。Rust 主对照使用 Vec<Box<Leaf>> 和 Vec<Entry>，比较等价结果、实际 DLL、优化 IR、反汇编和元素布局。Rust Vec 的 usize 长度与当前 Sharpest i32 表示不同，句柄体积差异不能推导完整进程内存结论。

官方语义参考：Rust Vec 的 guarantees/capacity 描述（https://doc.rust-lang.org/std/vec/struct.Vec.html#guarantees）、.NET List.Add/Capacity API（https://learn.microsoft.com/dotnet/api/system.collections.generic.list-1.add ，https://learn.microsoft.com/dotnet/api/system.collections.generic.list-1.capacity）。本 RFC 自行规定 Sharpest 的所有权、引用与失败行为。

本文完成集合逐项构造基础，后续 RFC 0018 已实现 IntoArray 显式消费转换。RFC 0019 随后实现 IntoIter/foreach 消费迭代。失败值表达、集合视图和通用集合继续建设；性能/真实内存/构建时间的全语言门槛保持未通过状态。
