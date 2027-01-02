# RFC 0296：可保存的 Index／Range 值

状态：原型。补充根设计的原生集合与视图接口，扩展[视图范围](0060-empty-views-span-ranges.md)及[数组范围复制](0081-array-list-copy.md)。

## 值与接口

~~~csharp
Index last = ^1;
Range middle = 1..^1;
Span<int> data = stackalloc int[] { 10, 20, 30, 40, 50 };
Span<int> view = data[middle];
view[last] = 7; // 修改data[3]
var bounds = middle.GetOffsetAndLength(data.Length); // Offset=1，Length=3
~~~

System.Index与System.Range是非借用、无拥有负载的readonly Copy结构体，可以声明局部／字段、传参／返回、存入元组／数组或合法的stackalloc缓冲区。它们只描述位置，不保留任何集合或延长集合借用；同一个值可以应用到不同长度的来源。

| 类型 | 支持接口 |
| --- | --- |
| Index | Index(int value,bool fromEnd=false)、int隐式转换、Value、IsFromEnd、Start、End、FromStart(value)、FromEnd(value)、GetOffset(length)、Equals(Index) |
| Range | Range(Index start,Index end)、Start、End、All、StartAt(start)、EndAt(end)、GetOffsetAndLength(length)、Equals(Range) |

`^expression`在值上下文产生Index；`start..end`产生Range，端点接受Index及现有标准整数到int再到Index的隐式转换。省略起点为Index.Start，省略终点为Index.End。显式类型、var、目标类型new、既有具名／可选参数和普通成员解析沿现有规则。原有用户索引器可以显式接收Index或Range，不额外引入自动Length／Slice模式索引器协议。

default(Index)是从起点计数的0；Index.End是从末尾计数的0，两者不是相同位置描述。default(Range)是0..0，Range.All是0..^0。Equals比较描述本身，而非针对某个来源解析后的偏移；两种类型提供名义IEquatable契约，可用于已有默认相等查询。未接通object装箱、ToString、GetHashCode及完整CLR接口，不宣称完整BCL类型兼容。

## 应用、边界与求值

数组、Span和ReadOnlySpan接受保存或计算得到的Index／Range值。Index作为元素下标，必须解析到`0 <= offset < Length`；Range必须满足`0 <= start <= end <= Length`。`^0`可以描述末尾空切片，不能访问元素。Range的Start／End可继续作为直接范围语法的端点，混合起点／末尾方向按运行时值换算。

数组范围结果保持独立拥有副本，仍仅支持Copy元素，不隐式克隆拥有资源；Span范围仍是原存储的借用切片，保留可写／只读权限，可用于拥有元素的视图。空数组结果沿既有零长度协议，不增加本机堆分配。保存位置本身不分配存储；数组结果及用户实参工厂的成本单独计算。

Index构造及隐式转换要求value非负，不要求它已经落在某个来源长度中。GetOffset仅做unchecked偏移换算，不验证实际集合边界；from-end值的换算可以得到负数。Range构造允许逆序或超出未来集合边界的非负端点，直到GetOffsetAndLength或实际切片时才检查顺序和范围。GetOffsetAndLength在非负length约定下返回命名元组`(int Offset,int Length)`。非法值／访问在数据解引用前panic，沿既有致命终止及退出70契约，不新增可捕获异常或展开清理。

接收者先求值，随后位置或范围实参各求一次；Range值及其端点按值快照，后续赋值不能改变已求出的早先端点。单独构造Range时，先完成第一个Index的非负检查，再求第二个端点；例如`Range r=(-1)..End()`不执行End。

既有直接下标语法保留原检查时机：数组的`a[start..end]`逐个检查Index端点非负值；Span直接范围中的整数／^整数端点沿现有优化降低，先计算两个端点再验证切片。不能把后一种形式的负数检查提前到第二个端点前；端点中显式调用Index构造仍执行该构造自己的非负检查。单独保存Range与直接Span范围因此具有不同的端点检查时机，定向差分及旧用例分别验证。

## 借用与来源

位置值独立于集合，但使用位置产生的元素引用或切片继续借用原来源。借用覆盖完整下标／范围求值，不能在实参工厂中覆盖、移动或使来源失效；结果活跃时保持来源权限，最后使用后恢复。只读结果不能写入，可写子视图沿原独占再借用规则。

泛型辅助函数可以接收Range并返回来源切片，返回契约只追溯集合参数，不把Range视作借用来源。局部拥有数组或stackalloc仍不能通过动态范围逃逸；空结果也不改变来源规则。数组范围副本结束复制后不保留来源借用。

## 表示与编译路径

当前Windows x64的Index使用一个32位有符号字段：非负值表示从起点计数，`~n`表示从末尾计数。大小／对齐为4／4 B；全部位模式都是合法描述，不声明额外niche。Range内嵌两个Index，大小／对齐为8／4 B、字段偏移0／4，不存集合地址、运行时借用表或拥有句柄。

接口主体采用按需嵌入的Index.sp／Range.sp源码库；仅嵌入声明的语法身份可取得非负／范围检查的编译器体，用户同名类型、成员或文件路径不能取得这些权限。显式声明System.Index／System.Range可以遮蔽库类型，但不能假定用户类型具有内建位置表示；需要内建值语法而类型被遮蔽时给出诊断。

HIR在既有索引／范围上保留编码及单次Range值实参，来源分析继续遍历实参效果。LIR沿现有借用预留、字段加载、整数运算、边界检查和切片构造降低，不新增LIR指令或原生运行时对象。动态方向用unchecked的32位整数运算解析；实际访问仍须通过原边界检查。只有直接`^`／`..`下标、没有位置值需求的程序不加载新增库类型，保留原降低路径。

本RFC不定义List的Index／Range下标、隐式Index到int转换、完整自定义切片模式或其他BCL成员；显式用户Index／Range索引器沿已有普通绑定。数组AsSpan的Index／Range入口及具名切片参数另见[RFC 0298](0298-array-span-windows.md)。

字符文本可按[RFC 0297](0297-span-split-ranges.md)将Split／SplitAny结果写入调用者的Span<Range>。这些结果只保存位置，分割完成后不保留文本借用；随后应用到文本时才建立对应切片的来源关系。

## 验证范围

短验证覆盖值构造／默认值／工厂、具名参数、描述相等、32位极端值、数组独立复制、Span可写结果与ref、只读／拥有元素视图、泛型借用返回、字段／元组／数组／stackalloc存储、来源及端点求值顺序、权限／逃逸拒绝，以及按需加载和类型遮蔽。少量Dev／Release原生执行验证有效组合和Release中不可删除的非法值／范围检查；没有长性能校准、旧原生矩阵或全仓回归。

示例见[index-range-values](../../examples/index-range-values/README.md)，实际结果、失败与验证边界见[进度](../进度.md)。Rust仍为性能、内存及生成代码质量主对照；紧凑布局和零位置值分配不替代整体性能、RSS、编译速度或相对GC速度验收。
