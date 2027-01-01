# RFC 0245：float／double 浮点基础

状态：原型。落实根设计第 4.4 节的浮点基础，当前后端仍为 Windows x64。Rust 对应标量为 `f32/f64`；布局和局部语义验证不证明运行性能、总内存或编译速度已经达到 Rust 目标。

## 表示与常量

`float` 为 IEEE binary32、4 B／align 4，`double` 为 binary64、8 B／align 8；均为 Copy／unmanaged，默认正零，全部位模式可表示，不提供标量 niche。字段、元组、数组与内部调用直接使用相应浮点值，不装箱、不增加每个标量的分配或对象头。HIR／LIR 常量与解释器沿已有 long 容器保存原始位模式，由类型决定解释；生成程序使用 LLVM float／double。

支持 f/F、d/D 后缀和无后缀 double 字面量、指数形式、const、默认参数、sizeof、默认构造，以及 MinValue／MaxValue／Epsilon／NaN／PositiveInfinity／NegativeInfinity 常量。类型别名保留身份。NaN 的具体常量表示及跨算术／精度转换的位模式不作稳定承诺；[显式原始位转换](0255-floating-bit-conversions.md) 保留输入的全部位，负零必须保留其可观察符号。

## 运算与转换

支持一元正负号、加减乘除和余数、增减、复合赋值及比较。运算按表达式的 float／double 精度舍入，整数可隐式转两类浮点，float 可隐式转 double；double 转 float、浮点转整数／枚举需要显式转换。double 参与时提升到 double，否则 float 参与时提升到 float，不把整数位模式当浮点数使用。

NaN 与任何值（包括自身）的 == 为 false、!= 为 true，四种有序关系均为 false；正负零比较相等，1／±0 分别产生正负无穷。浮点除零不触发整数 panic，0／0 和无效余数产生 NaN；溢出产生相应无穷，下溢按正常 IEEE 渐进下溢处理。checked 不改变浮点算术和浮点精度转换的这些行为。

浮点到整数先向零截断。checked 验证截断后的完整数学值，NaN、无穷或越界进入既有 panic 70；负小数 -0.9 转 uint 得到 0，255.9 转 byte 得到 255，不能用截断前的错误边界拒绝这些值。LLVM 检查使用有序比较，NaN 无法绕过。

运行时 unchecked 浮点转 int／uint／long／ulong／nint／nuint 采用明确的饱和契约：NaN 为零，低于范围取最小值，高于范围取最大值；窄整数沿固定 .NET 10 执行的共同语义，先饱和转 int，再保留目标低位。使用 LLVM fptosi.sat／fptoui.sat，避免直接 fptosi／fptoui 对越界值产生 poison。该契约不承诺复现旧版 CLR 或不同架构对未指定边界值的历史行为。

C# 编译期 unchecked 浮点到整数常量转换与运行时饱和分开：目标范围内转换正常折叠，NaN、无穷和超出目标范围的常量按固定 Roslyn 结果折叠为零；默认 checked 常量语境拒绝非法转换。普通表达式中的语言常量转换也保留这个差异，例如 unchecked((byte)257.9) 为 0，普通 double 变量 257.9 在运行时 unchecked 转 byte 为 1。

不支持浮点位运算、移位或逻辑真假转换。普通内建二元运算和元组比较使用 IEEE 运算符语义；只读记录的值相等语义沿共同 C# 行为，把两侧 NaN 视为相等。记录哈希归一化正负零及全部 NaN，使相等记录具有相同哈希；哈希数值不与 CLR 逐位绑定，允许碰撞。

## 原生生成与余数

使用无 fast-math 标志的 fadd／fsub／fmul／fdiv、fneg、fpext／fptrunc、signed／unsigned 整数转换及有序／无序 fcmp。不添加 reassoc、nnan、ninf、nsz 或 contract，也不自动生成 FMA；前提为当前可执行程序默认的舍入环境，外部修改舍入模式的 API 尚未开放。32 位整数区间分析对浮点值和比较保守放弃事实，不能把浮点位模式拿来证明数组边界或整数余数性质。

`%` 按截断商的余数定义实现，保留被除数符号和零的符号。按需生成一个内部 double helper：分解符号、指数与有效数，用整数移位／减法精确完成二进制余数，再编码正常／次正规结果；NaN、无穷、零除数与绝对值关系先显式处理。float 输入可精确扩展到 double，经 helper 后收回 float。不通过 x-trunc(x/y)*y 计算，不额外引入 CRT fmod 或数学库闭包；该实现尚未与 Rust 余数性能进行对照，不能据此宣称性能优势。

## 组合能力与边界

支持字段、结构体／记录、元组、受限泛型及 unmanaged、可空值及提升运算、in/ref/out、数组／List／Span、stackalloc、只读静态视图、集合表达式及数值转换展开、条件表达式和既有方法重载。静态视图编码真实浮点位模式，整数元素先作数值转换；操作数可静态编码的 IsNaN／IsFinite／IsInfinity 先求真实分类结果，再编码布尔0／1，聚合字段同样处理，细则见 [RFC 0136](0136-static-readonly-span-data.md)。展开和直接元素在解释器与原生路径使用相同转换。

提供 float／double 的 IsNaN、IsFinite、IsInfinity、IsPositiveInfinity、IsNegativeInfinity、IsNegative 单参静态分类查询；不作为语言常量调用。浮点常量／关系／逻辑／捕获模式、switch、可空与递归叶查询见 [RFC 0246](0246-floating-patterns.md)，使用独立浮点模式域处理 NaN、正负零和相邻可表示值。浮点元素搜索／SequenceEqual 和 List 首匹配删除见 [RFC 0247](0247-floating-collections.md)，NaN／零按默认值相等处理。基础 Math／MathF、平方根与四种取整见 [RFC 0248](0248-floating-math.md)。相邻可表示值见 [RFC 0253](0253-floating-step.md)，System.BitConverter 的八个同宽原始位转换见 [RFC 0255](0255-floating-bit-conversions.md)；位转换不是数值 cast，也不是语言常量，不扩展完整 BitConverter。暂不实现完整数学／浮点 BCL、浮点格式化或插值；不能按字节相等处理 NaN 和负零。浮点可作为记录的普通字段和集合的存储元素。

Main 仍只返回 int／void，float／double 按值参数与返回值的外部 C 导出由 [RFC 0250](0250-numeric-scalar-exports.md) 定义，相应缓冲区见 [RFC 0251](0251-numeric-buffer-exports.md)。decimal、Half、SIMD、更广 ABI、其他平台和完整 C# 数值兼容另行推进。

## 验证

固定 Roslyn／.NET 只用于共同语义核对，Rust 仍是性能、内存及生成代码质量主对照。定向验证覆盖布局、常量与运行时的区别、精度、NaN／无穷／正负零／次正规数、转换边界、借用资源配对和少量带超时的原生正常／panic 程序；余数使用固定边界和种子生成的 IEEE 位模式，比较独立宿主结果并调用禁止内联的原生 helper 入口。原始过程产物只存本机忽略目录。

实际批次、失败修正与范围写入[进度](../进度.md)，用法见[浮点示例](../../examples/floating-point/README.md)。本 RFC 不构成完整语言、性能、内存或跨平台验收通过结论。
