# RFC 0019：拥有迭代器与显式消费 foreach

日期：2026-12-24。状态：本文定义的数组/List 消费迭代子集已实现。依赖 RFC 0014–0018，对应根设计第 6.7、8.3–8.5 和 11 节。

集合展开及List构造、AddRange、InsertRange的显式消费来源由[RFC 0318](0318-consuming-collection-sources.md)扩展；复用本文的游标推进、元素转交及耗尽后基地址释放。

## API 与范围

```csharp
List<Leaf> values=new(8);
values.Add(new() { Value=7 });
OwnedIterator<Leaf> iterator=values.IntoIter();
foreach(var item in iterator)
{
    Consume(item);
    break;
}
```

数组和 List 的无参数 `IntoIter()` 消费接收者，返回内建 `OwnedIterator<T>`。类型可写为 `Sharpest.Collections.OwnedIterator<T>`，也支持 var 推断。它是独立的不可隐式复制拥有值，支持局部/拥有字段、移动/覆盖/自移动、按值参数/返回、in/ref 及固定来源的借用句柄返回。不是仅在 foreach 位置识别的语法包装，也不引入运行时 IEnumerable、装箱或额外堆对象。

foreach 接受拥有迭代器并消费它，源表达式只求值一次。可直接写 `foreach(var item in values.IntoIter())`；退出后源集合与源迭代器均已移动，不能再次使用。break 消费并清理剩余部分，不保留可恢复的迭代会话。当前没有 Next/MoveNext/Current、反向遍历、克隆或借用迭代器的公开 API。

普通数组/List 的隐式借用 foreach 和视图的 ref/ref readonly foreach 已由 [RFC 0021](0021-borrowed-iteration.md) 定义，元组声明解构见 [RFC 0126](0126-tuple-foreach.md)；await foreach、ref 解构及用户枚举器模式仍给出诊断。不能把普通 C# foreach 静默解释为消费来源。迭代器没有合法 default，不能直接 new、索引、切片或读取 Length。元素范围沿用数组/List：int/bool、非静态 class/struct；直接连续存储元素不能再是数组、List、Span 或迭代器。named 元素可拥有这些容器/迭代器字段。

## 表示与转交

当前 Windows x64 表示为 `{ ptr data, i32 length, i32 next }`，16 B、align 8、偏移 0/8/12。data 始终是原分配的基地址，不能随游标推进而丢失。满足 `0 <= next <= length <= int.MaxValue`。

IntoIter 原样转交数组缓冲区或 List 有效前缀及其原缓冲区，不缩容、不复制元素、不增加分配。List 备用容量保留到迭代器释放，但不成为有效元素，不能读取或执行 drop。正常释放只递归清理 `[next,length)`，然后释放基地址一次；没有逐元素有效位图、运行时借用表或引用计数。

每次取得下一项时，编译器检查尚有元素，按值取得当前槽位，并在执行循环体前推进 next。Copy 元素按值复制，非 Copy 元素转交所有权；已经取得的元素归循环变量或其后继拥有者。无需清空缓冲区中的已消费前缀，清理也不能重新扫描前缀并依靠空值避免重复释放。

in/ref readonly 来源不可消费；ref 输入可以消费，但必须在所有正常返回路径恢复完整输入。活跃的集合/数组/迭代器及元素借用阻止冲突移动，最后使用后恢复权限。已有地址保留规则同样适用。普通索引移出拥有元素仍然禁止，消费迭代通过独立协议取得元素。

## 循环变量与退出

foreach 变量的**绑定位置只读**：不能重新赋值、增减或作为可写 ref；struct 的内嵌值字段同样不能直接写入。class 负载仍可修改，struct 内 class 字段所指负载也可修改。例如 `item.Value++` 对 class 元素合法，`item.Tag++` 对 struct 元素不合法，`item.Left.Value++` 在 Left 是 class 时合法。

绑定只读不等于取消所有权转交。可以消费整个 item，或按已有部分移动规则消费 struct/class 的拥有字段。移动后使用照常诊断。若需要修改整个 struct，可先把 item 移动到普通局部。in 的既有契约另外冻结位置及负载，不能用 foreach 的浅绑定规则放宽它。

每轮有独立的变量作用域：正常离开、continue、break 和 return 都结束当前元素的拥有状态。随后继续迭代或清理剩余后缀。返回当前拥有元素时，先把它移动到返回值，再清理当前仍有的字段、剩余元素和缓冲区；返回元素由调用方拥有。嵌套循环按相应循环的作用域深度退出。相邻 foreach 可重复使用同一变量名，内外嵌套同名、外层变量冲突和迭代变量越域使用仍诊断。

panic/越界/分配失败继续采用终止约定；本 RFC 不引入异常展开、用户析构或可恢复 OOM。

## 编译与独立执行

HirIntoIterator/LirIntoIterator 显式消费输入并初始化输出；HirForEach 降低为拥有隐藏迭代器的作用域、循环测试和每轮元素作用域。HasNext 读取迭代器，Next 修改游标并初始化元素拥有者，借用/定值/区间与借用返回分析均遍历新节点。隐藏拥有者不进入完整表达式临时清理列表。

LLVM 按 next 开始生成后缀 drop helper，class/struct 拥有字段递归清理也认识迭代器。Next 的重复越界防护可在证明安全的正常循环中由 O2 消除，开发态和发布态使用相同资源语义。布局在 LLVM 发射前核对，错误布局阻止生成对象文件。

HIR 解释器直接执行 HIR，独立维护缓冲区身份、长度、游标和隐藏拥有者。可达性只包括尚未消费的后缀；已经转交的元素不能继续借旧缓冲区被当成存活根。原生观察测试将未初始化 List 缓冲区填入 0xA5，逐项核对地址、分配字节、释放顺序、累计与峰值 payload。

C# 正例值对照使用测试专用 IEnumerable 适配器，它只比较输出；Sharpest 的消费规则、无额外分配、后缀清理和实际代码生成由独立测试及实际原生产物验证。

## Rust 主对照与后续

Rust 使用 Vec::IntoIter，覆盖全部构造后提前退出、数组所有权转交及内嵌拥有 struct 的部分字段移动。保存实际 DLL、IR、反汇编、布局、独立 oracle 和指纹；不从更小句柄、较短函数或更少 alloca 推导速度或进程内存结论。

借用 foreach、迭代器视图/适配器、显式取下一项及可恢复迭代协议、List 视图、可恢复失败、用户泛型、跨包契约和正式健全性评审继续建设。RFC 0020 随后接通扩容/缩容重分配。历史 Rust 性能差距、allocator 内部复制/峰值及广泛工作负载的验收仍需继续处理。
