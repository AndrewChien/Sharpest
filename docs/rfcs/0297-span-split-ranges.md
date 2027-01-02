# RFC 0297：调用者范围缓冲区的字符分割

状态：原型。补充根设计的原生文本接口，复用[可保存的Index／Range值](0296-index-range-values.md)、[字符空白裁剪](0295-span-trim.md)及[连续子序列搜索](0293-span-sequence-search.md)。

## 接口

~~~csharp
ReadOnlySpan<char> source = [' ', 'a', ' ', ',', ' ', '7', ' '];
Span<Range> fields = stackalloc Range[4];
int count = source.Split(fields, ',', StringSplitOptions.TrimEntries);
ReadOnlySpan<char> value = source[fields[1]]; // ['7']，借用source
~~~

ReadOnlySpan<char>支持以下实例形式，返回写入destination的Range数量：

| 方法 | 必需参数 | 可选参数 |
| --- | --- | --- |
| Split | Span<Range> destination、char separator | StringSplitOptions options=None |
| Split | Span<Range> destination、ReadOnlySpan<char> separator | StringSplitOptions options=None |
| SplitAny | Span<Range> destination、ReadOnlySpan<char> separators | StringSplitOptions options=None |

Split的字符形式按单个UTF-16码元分割；序列形式按完整非重叠子序列分割。SplitAny按候选集合中的任一码元分割，重复候选不创建额外分隔。所有Range使用相对当前source视图的从起点计数偏移，半开区间[start,end)，不带from-end方向，不包含分隔符。应用`source[fields[i]]`时才建立文本借用，不生成拥有字符串或字符副本。

StringSplitOptions沿命名枚举与位运算：None=0、RemoveEmptyEntries=1、TrimEntries=2；两标志可组合，未知位或负值在执行分割前panic。枚举采用现有int底层表示，当前不扩展通用Flags属性或装箱反射。

支持具名destination／separator／separators／options重排、普通及目标类型集合表达式、条件／switch集合分支、既有数组到Span及只读视图转换。Split无类型default／new不能唯一选择字符或序列，报告SHP3054，应显式给出char或字符视图；SplitAny当前只开放字符集合，`[]`可按该子集得到目标，完整.NET的字符串候选集合重载未开放，跨语言参考需显式ReadOnlySpan<char>.Empty避免歧义。原生string为UTF-8拥有文本，不能隐式作为UTF-16分隔符；先显式编码转换或使用字符缓冲区。

本接口接收者为ReadOnlySpan<char>，可写来源应先保存只读视图。静态MemoryExtensions、显式方法类型实参、方法组、string.Split、返回枚举器的Split／SplitAny、字符串候选集合、泛型或byte分割不在本RFC范围；用户普通同名方法及无关接收者的源码扩展沿既有解析。

## 空白、空项与有限容量

Split的空序列分隔符不拆分source。SplitAny的空码元集合使用与Trim相同的25个固定空白：U+0009–000D、0020、0085、00A0、1680、2000–200A、2028–2029、202F、205F、3000。NUL、180E、200B、FEFF及代理码元不是空白，不执行文化比较、Unicode规范化或UTF-8解码。

TrimEntries只裁剪每段的首尾空白，Range端点指向裁剪后的实际位置；中间内容保持。RemoveEmptyEntries在裁剪后判断是否为空；只有TrimEntries时，空白段仍产生零长度Range。None保留首／尾及连续分隔符之间的空项；空source在有容量且未RemoveEmptyEntries时产生一个空Range。

destination为空时返回0。容量为1时只考虑整个source，必要时裁剪；若启用RemoveEmptyEntries且整个结果为空则返回0，否则写入一个完整范围。容量更大时依序写入匹配段，最后可用槽用于尚未处理的整个剩余文本，范围可以包含后续分隔符；启用RemoveEmptyEntries时，在选取最后一项的起点之前继续跳过应去除的空项。最后剩余范围仍按TrimEntries裁剪两端。返回值始终不超过容量，已写入数量以外的destination内容保持，允许复用已有缓冲区。

例如source为`a,b,c`且容量2、None时，结果描述`a`和`b,c`，不是静默丢弃`c`。source为`a,,b,c`且容量2、RemoveEmptyEntries时，最后一项从`b`起，保留`b,c`。有限容量行为以固定参考的短差分验证，不以无限结果再截断代替。

## 求值、借用与资源

接收者先求值，显式参数按源码顺序各求一次，再按形参位置传递，默认选项不引入用户效果。即使source或destination为空，仍执行实参工厂；全部实参求值完成后才验证options，非法选项不能先于后续实参中的panic。

source及码元序列参数在完整调用期间共享借用，可以只读重叠。destination沿普通可写Span调用的独占权限规则，借用覆盖后续实参求值及所有写入；不能在分隔符或选项工厂中覆盖／移动source或destination。既有隐式数组到可写Span转换会立即建立独占视图，因此`source.Split(array, Separator(array.Length))`仍拒绝，应先保存容量或分隔符再传目标；本接口不放宽整段借用规则。

调用返回int，目标保存的Range只有位置数据，不保留来源或候选集合借用。辅助函数可以分割局部字符数组到调用者的范围缓冲区，返回时释放局部数组；调用者须自行在正确文本上解释范围。调用结束后可修改／移动来源和目标；后续按范围取得的文本切片仍须遵守原借用与逃逸限制。

分割算法自身不申请堆缓冲区、结果集合、位置数组或预处理表；调用者提供destination，源和分隔符保持。单码元／空白形式对所扫描输入为线性时间；序列与集合搜索沿既有实现，最坏为输入长度乘分隔符长度。辅助状态固定大小，结果存储由调用者容量决定，用户实参工厂及调用者自己创建的数组成本另计。保存范围不代表拥有文本，零分配不代表总体性能或RSS达标。

## 实现与验证边界

按需嵌入SpanSplit.sp实现字符／序列／集合入口、有限容量循环、裁剪和范围写入；StringSplitOptions.sp提供枚举。复用普通函数、Range构造、既有IndexOf／IndexOfAny、视图及整数运算，不增加HIR／LIR指令或原生运行时对象。仅编译器实际嵌入的CheckOptions声明可取得未知位检查体，用户同名方法或路径不能取得特权；同名源码枚举可以遮蔽门面，但不能冒充内建分割选项。

短验证覆盖小输入的容量0–6与四种选项组合、空／连续／边缘分隔符、多码元非重叠、全部固定空白及代表性非空白、输出后缀保持、偏移视图、目标复用、具名求值顺序、临时目标、局部文本清理、泛型调用与借用冲突。少量Dev／Release原生执行覆盖组合结果和Release忽略结果仍验证非法选项；没有长性能校准、旧原生矩阵、历史回放或全仓回归。

示例见[span-split](../../examples/span-split/README.md)，实际验证、失败与范围见[进度](../进度.md)。Rust仍为性能、内存及生成代码质量主对照；C#差分用于上述共同语义，不是主性能验收。
