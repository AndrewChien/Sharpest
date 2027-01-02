# RFC 0282：System.Array 只读谓词查询

状态：原型。补充根设计第5.5节的数组 API，复用 [List 正向谓词查询](0218-list-predicate-queries.md)及[取值与反向查询](0219-list-find-and-reverse-queries.md)的扫描、短路和 Copy 快照。

## 调用与结果

~~~csharp
int[] values = { 1, 7, 3, 7 };
bool any = Array.Exists(values, static item => item == 7);       // true
bool all = Array.TrueForAll(values, static item => item > 0);   // true
int first = Array.Find(values, static item => item > 1);        // 7
int last = Array.FindLast(values, static item => item < 7);     // 3
int index = Array.FindIndex(values, 2, 2, static item => item == 7); // 3
int before = Array.FindLastIndex(values, 2, 2, static item => item == 7); // 1
~~~

各入口为泛型方法，元素类型可推断或显式提供，回调为非空、独立名义的 `Predicate<T>`。支持既有无捕获 lambda、静态方法组与委托值；`Func<T,bool>` 不隐式替代，捕获／多播边界保持。

| 入口 | 重载中 array 后的参数 | 结果 |
| --- | --- | --- |
| Exists | match | 首次匹配返回 true；空数组返回 false |
| TrueForAll | match | 首次不匹配返回 false；空数组返回 true |
| Find | match | 首个匹配的完整 Copy 值，未命中返回 default(T) |
| FindLast | match | 末个匹配的完整 Copy 值，未命中返回 default(T) |
| FindIndex | match；startIndex, match；startIndex, count, match | 正向首个匹配的数组绝对下标，未命中返回 -1 |
| FindLastIndex | match；startIndex, match；startIndex, count, match | 反向首个匹配的数组绝对下标，未命中返回 -1 |

支持具名实参、别名、静态导入和源码同名遮蔽。回调按值接收元素，修改 Copy struct 参数不会回写数组；Find／FindLast 返回回调执行前的原元素快照。未命中默认值按既有布局构造，不执行用户无参构造；bool? 等允许非零 null 表示，可空委托得到 null。

## 元素能力与泛型

全部查询要求非借用 Copy 元素，包含已有数值、bool、枚举、适用的结构体／记录、可空值和委托。拥有 class、string、嵌套拥有数组及含拥有字段结构体不能被隐式按值复制，报告 SHP3057，即使数组或窗口为空。

Find／FindLast 另要求合法默认值，没有默认值的非空委托及含必需委托字段的结构体报告 SHP3005。Exists／TrueForAll／FindIndex／FindLastIndex 不需要默认值，可以查询非空委托元素。谓词本身始终须为合法非空 Predicate。

用户泛型须在模板中证明能力；当前 unmanaged 约束可以提供 Copy／默认值证明，闭合实例仍复核。无约束 T 不能因具体调用用了 int 而获得额外能力。

运行库 Array.sp 保留真实泛型循环与转发体。编译器只给实际内嵌方法 AST 的类型参数赋予内部 Copy／默认值证明，并在每个门面调用绑定处验证实际元素；证明不参与普通用户重载约束筛选，也不等同于 unmanaged。用户同名声明、伪造 `<sharpest-runtime>/Array.sp` 路径及普通泛型模板不会取得这些证明。不新增语言约束语法。

## 求值顺序、借用与范围

全部实际参数按源码顺序各求值一次并保存快照；array: 可以位于其他参数之前、之间或之后。数组实参求值处开始共享借用，后续实参可共享读取，不能修改、替换、移动或释放来源；在数组实参之前的修改按正常顺序执行。空数组和零窗口也先执行谓词工厂，再进行范围检查；未使用查询结果不省略参数、范围或回调效果。

查询支持 in／ref readonly 来源，不消费数组或保存借用；正常结束后可继续修改、移动及清理来源。活跃独占元素引用或可写视图阻止查询，沿既有保守重叠规则检查。临时数组在调用结束后正常清理。

正向范围要求 `0 <= startIndex <= Length`、`0 <= count <= Length - startIndex`；仅起点重载扫描到末尾，完整重载扫描全部数组。允许末端零窗口，不先计算可能溢出的 startIndex + count。

反向起点为包含式：非空数组要求 `0 <= startIndex < Length`、`0 <= count <= startIndex + 1`，按 startIndex、startIndex-1 的顺序扫描；仅起点重载扫描到0。空数组只允许起点 -1 且 count 为0，完整重载自动采用这个空范围；空数组起点0非法。这与 [Array.LastIndexOf](0278-array-index-search.md) 的空数组兼容规则不同。

全部参数结束后先校验范围，合法后才调用谓词；空／零大小元素数组也保留检查。非法范围沿致命 panic，原生退出70；共同 C# 差分中的对应非法范围抛 ArgumentOutOfRangeException，Sharpest 不模拟可恢复 CLR 异常。回调 panic 沿既有致命终止契约。

## 实现与资源边界

复用 HirListPredicateQuery，数组来源在源码参数次序中使用 -1 标记，其他参数按正式位置保存；借用返回分析、HIR 解释器和 lowering 均在该位置处理来源。List 保持先处理实例接收者的规则。独立解释器自行检查范围并按方向扫描。

Lowering 通过既有 LirNewView 建立经验证的只读窗口，复用共享借用、内部元素地址、间接 Predicate 调用、短路分支及默认值槽；逆向窗口不反转实际存储。不新增 LIR 指令、LLVM helper、数组布局或委托包装，也不开放方法组转换（SHP3058）。拥有元素按值查询仍未开放；Array.ForEach的按序Action遍历见 [RFC 0285](0285-array-for-each.md)；同长度数组映射见 [RFC 0283](0283-array-convert-all.md)，Array.FindAll的独立数组筛选见 [RFC 0284](0284-array-find-all.md)。

查询算法最坏扫描 O(n)，另加回调成本，辅助存储为固定数量的句柄、游标、委托与 Copy 值；不新增查询堆分配或重分配。输入表达式、谓词工厂及回调自己的分配另计。Rust 仍为性能、内存与生成代码质量主对照，上述资源契约与短功能检查不构成总体性能或相对 GC 速度验收。

示例见 [array-predicate-queries](../../examples/array-predicate-queries/README.md)。实际短验证范围、原始失败及修正写入 [进度](../进度.md)，不运行长性能校准、全仓回归或历史回放。
