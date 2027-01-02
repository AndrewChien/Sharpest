# RFC 0021：集合借用视图与借用 foreach

日期：2026-12-24。状态：Windows x64 当前元素子集已实现。依赖 RFC 0014–0020。

## 源码与兼容性

数组、List、Span 和 ReadOnlySpan 的普通 `foreach (var item in source)` 保留来源所有权。Copy 元素按值复制到只读绑定；唯一 class 和拥有型 struct 元素隐式成为 `in` 只读元素借用。循环不会消费、复制或释放拥有元素，也不会调用 IntoIter。需要消费时仍显式写 `source.IntoIter()`，沿用 RFC 0019。

这是明确的 C# 语义兼容边界：C# class 的普通 foreach 变量可以修改共享对象负载，Sharpest 的拥有型普通迭代变量禁止此操作；拥有型 struct 的普通迭代也不会复制所有权。迁移工具应引导只读使用、显式 ref 视图遍历或 IntoIter 消费，不能把这种差异描述成完全兼容。

List 的可写视图入口使用既有 C# 拼写：

```csharp
Span<Item> view = CollectionsMarshal.AsSpan(items);
foreach (ref var item in view) item.Value++;
foreach (ref readonly var item in view) sum += item.Value;
```

接受完整限定名 `System.Runtime.InteropServices.CollectionsMarshal.AsSpan(items)`。该内建入口接收单一、无命名/修饰符的 List 来源，返回其 **Count 项有效前缀**，不暴露 Capacity 的未初始化尾部。支持现有 Slice、Span→ReadOnlySpan 转换、参数和单一稳定输入的视图返回。普通数组到视图转换保持原有规则；没有给 List 伪造 BCL 不存在的实例 AsSpan 方法，也没有隐式 List→Span 转换。

显式 `ref` / `ref readonly` foreach 需要 Span/ReadOnlySpan 来源；数组使用 AsSpan，List 使用 CollectionsMarshal.AsSpan。可写 ref 需要可写来源，允许修改负载、替换整个拥有元素和传给须恢复有效值的 ref 函数。只读来源不能提升权限。当前元素不能通过按值读取移出而留下空洞，继续使用 SHP3014。消费迭代器仍不接受 ref 遍历。

## 借用与失效

视图、当前元素及其子字段沿用整个底层容器的保守权限。存活借用阻止原容器的重绑定、移出、IntoArray、IntoIter、Add/扩容及冲突写入；即使 Add 有剩余容量也不特别放行。只读重借用可以共享，独占重借用暂停父权限；不证明不相交元素/区间。

借用按 CFG 最后使用恢复权限。若循环还要进入下一轮，隐藏视图的下一次使用保持来源借用存活；在 break/return 路径最后一次使用后，没有其他活跃别名时可恢复来源操作。不能用“整个语法循环一律冻结”替代路径检查。迭代变量仅在本轮作用域可见，相邻循环允许同名变量；动态元素引用仍不支持从函数返回，不能借此绕过 RFC 0011/0015 的来源契约。

来源只求值一次，长度/指针快照在进入循环前建立。直接临时数组/List、临时拥有者字段及其 Slice/AsSpan 来源的拥有根延长到循环退出，覆盖空集合、break、continue、return 和嵌套循环。已有变量不转移给循环；循环退出后仍可使用。仅延长真正包含底层存储的临时拥有根，其余完整表达式临时量仍及时清理。普通局部视图从临时来源逃逸的限制继续保留，不因 foreach 临时寿命规则而放宽。

## 降级、边界与资源

HIR 复用 HirForEach，按来源区分消费迭代器与借用视图。LIR 复用视图、长度、索引、引用与 CFG，建立隐藏视图快照和编译器私有索引。Copy 元素装入局部槽；in/ref 元素绑定真实地址和静态子借用，没有独立拥有元素的槽位。HIR 解释执行器独立绑定 RuntimePlace，逐项结束别名，临时拥有者进入 HiddenOwners 并在所有退出路径清理；来源位于临时 List 的元素/嵌套字段时，仅沿外层 Count 有效前缀查找拥有根，不能提前清理外层 List。

编译器私有索引初值为 0，只有在 `index < snapshot.Length` 成功后取地址，每轮至多递增一次且用户无法修改。成功进入的最大索引为 int.MaxValue−1，故递增不回绕。仅该取地址指令标记 BoundsProven，在 LLVM 发射时省略重复元素越界终止检查；来源切片范围与用户手写索引继续检查。单独的 LIR 检查和 O0/O2 越界终止用例守住这一边界。

不引入运行时 IEnumerable/IEnumerator、装箱、版本计数器、借用表或额外堆分配。原生资源观察覆盖正常/提前退出、临时拥有字段、元素替换、嵌套与备用空间填充；视图本身无 drop，拥有元素只由容器最终清理或显式替换清理。GC 策略选择维持根方案约束。

## 验证与后续范围

44 个共用程序分别核对 C# 值结果、独立 HIR 所有权/资源与 O0/O2 原生输出；30 项权限、类型、来源与逃逸负例；3 项索引证明/实际越界检查。C# 值 oracle 对这些程序使用 C# 13，以识别 .NET 10 Span 枚举器的 ref struct 接口元数据；Sharpest 的解析设置和本 RFC 使用的 C# 12 语法不变。17 条新增手写原生轨迹在真实/必定搬迁分配器与 O0/O2 下核对。

Rust 主对照为 Box 切片与 Vec 的 iter/iter_mut，保存实际 DLL、优化 IR、反汇编和布局。修正前后证据与尚存代码生成差距见 `benchmarks/codegen/2026-12-24-borrowed-iteration.md`。RFC 初次实现轮没有新增计时和进程内存测量。随后独立 21 进程计时核验 5,244,120 个输出；integers 仍慢 Rust 约 4.8%–7.2%，mutate 未确认回退，五个新降级候选全部撤回，语言语义和本文私有索引实现不变。补证见 `benchmarks/codegen/2026-12-24-borrowed-iteration-costs.md`；不能由局部计时、指令或句柄大小推导 Rust 完整性能/内存目标已完成。

元组声明解构 foreach 已由 [RFC 0126](0126-tuple-foreach.md) 接通，沿用本文的来源寿命和权限；用户枚举器的同步按值模式见[RFC 0307](0307-pattern-foreach.md)；await／ref 解构 foreach、用户泛型、视图重新绑定/default、动态路径借用返回、多来源生命周期、ref struct、stackalloc、可恢复失败、用户析构和正式健全性评审继续单独推进。

语法/API 参考：[C# foreach 官方说明](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/statements/iteration-statements#the-foreach-statement)、[CollectionsMarshal.AsSpan 官方契约](https://learn.microsoft.com/en-us/dotnet/api/system.runtime.interopservices.collectionsmarshal.asspan)、[Rust slice 迭代接口](https://doc.rust-lang.org/std/primitive.slice.html#method.iter)。Sharpest 的冻结权限、临时寿命和隐式拥有元素借用以本 RFC 为准。
