# RFC 0247：浮点集合搜索与序列相等

状态：原型。在 [RFC 0245](0245-floating-point.md) 的 float／double 基础上扩展已有集合查询；当前原生目标仍为 Windows x64。

## 接口与相等契约

Span<float>／ReadOnlySpan<float> 和对应 double 视图支持 IndexOf(value)、IndexOfAny(value0,value1) 和 SequenceEqual(other)；List<float>／List<double> 支持 IndexOf(item)、Contains(item) 和 Remove(item)。参数个数、具名参数、单次求值和结果类型沿用 [RFC 0089](0089-index-of.md)、[0077](0077-index-of-any.md)、[0067](0067-scalar-sequence-equal.md)、[0204](0204-list-scalar-search.md) 和 [0216](0216-list-scalar-remove.md)。

这些 API 使用默认浮点值相等：普通数值按对应精度比较，正负零相等，任意两个 NaN 相等，包括不同符号和载荷；NaN 与非 NaN 不等。普通浮点 ==／!= 运算符继续使用独立的 IEEE 运算符语义。不能把这些 API 降低成单独的有序 ==，也不能用原始字节比较替代浮点值相等。

IndexOf／IndexOfAny 返回逻辑视图内首匹配下标，未命中或为空返回 -1；List 只搜索 [0,Count)，备用容量、Clear 后或移除后留下的旧槽不参与匹配。Contains 返回是否命中。Remove 只删除首匹配项，有序搬移后缀并保持容量；未命中保持有效元素和 Count。捕获、读取与搬移均保存元素原值，不归一化输入的 NaN 或零位模式。

SequenceEqual 要求两侧元素类型相同，长度不同返回 false，双方为空返回 true；这两个路径完成实参求值但不读取元素。其他情况逐位置按上述值相等判断。不能用 float→double 的标量转换隐式改变整个视图的元素类型；needle 则允许已有合法的标量隐式转换。

~~~csharp
ReadOnlySpan<double> left = [double.NaN, -0.0, 2.5];
ReadOnlySpan<double> right = [-double.NaN, 0.0, 2.5];
bool same = left.SequenceEqual(right); // true
int first = left.IndexOf(double.NaN);  // 0
~~~

## 权限与资源

搜索和序列相等建立临时共享借用，来源在实参求值及查询结束前受保护。空输入仍执行实参副作用；IndexOfAny 的两个 needle 按源码顺序求值，逆序具名参数保持顺序。结果不保存来源，查询不消费、分配、复制或修改存储。

Remove 沿用两阶段独占预留：允许实参暂时共享读取同一 List，实参完成后激活独占权限，再搜索和删除。in／ref readonly、仍活跃的元素引用或视图、实参中的清空／移动／替换冲突均按原有规则拒绝。即使实际未命中也必须满足静态权限。删除复用已有 RemoveAt 路径，不新增分配、重分配或缩容。

## 中间表示与原生实现

继续复用 HirIndexOfAny／LirIndexOfAny、HirSequenceEqual／LirSequenceEqual 和 HirListRemove，双值形式不增加比较器对象或新 LIR 操作；后续三值及集合搜索的表示与相同浮点语义见 [RFC 0260](0260-index-of-any-overloads.md)。解释器通过解码后的浮点值相等独立实现 NaN／零契约；整数仍沿原值比较。

搜索 helper 从单纯位宽身份扩展为 LLVM 存储类型身份，float／i32、double／i64 可以同时存在于同一模块。浮点使用128位向量，每块4个float或2个double；有序 fcmp oeq 与双方 fcmp uno 的合取按 lane 合并。首匹配沿原掩码／非零 cttz 路径返回；尾部执行相同的标量值相等。整数 helper 保留原比较与掩码逻辑。

浮点 SequenceEqual 按需生成 float／double 独立内部 helper，同样按完整向量和标量尾部比较。原入口先验证等长与判空；helper 也以逻辑剩余长度控制加载。向量仅在剩余元素不少于整块时加载，align 1，不假定切片按16字节对齐，不跨逻辑视图边界。长度和游标使用64位，结果仍为 int 下标或 bool。只读输入可重叠，不添加 noalias。

浮点序列相等不调用 memcmp；只有模块实际含整数／bool 的序列比较时才声明该外部入口。浮点 helper 不引入 CRT 数学调用、运行时 comparer、装箱或新分配，也不新增 CPU 指令集要求。默认不开启 fast-math。

## 验证与边界

定向测试以固定 Roslyn／.NET 核对共同语义，检查 NaN／正负零／无穷／次正规数、首匹配、有效前缀、容量、求值顺序、权限和资源配对；短长度及偏移覆盖完整向量、尾部和视图外哨兵。少量带超时的 Release 原生程序检查两类精度，以及与整数 helper 同模块共存。实际批次和失败修正写入[进度](../进度.md)，可运行输入见 [floating-collections](../../examples/floating-collections/README.md)。

这类默认相等与 Rust 浮点普通 == 对 NaN 的语义不同；后续 Rust 主对照必须提供相同的 NaN／零契约和工作量。向量代码、局部资源配对和短程序成功不证明整体运行性能、总内存或编译速度达到目标。

自定义比较器、用户 IEquatable、可空／枚举／用户结构体搜索、开放泛型数值搜索、静态 MemoryExtensions 调用及更多重载仍按各自范围推进；本功能不扩大外部 C ABI，不实现浮点格式化或完整数学 BCL；独立基础 Math／MathF 与取整能力见 [RFC 0248](0248-floating-math.md)。
