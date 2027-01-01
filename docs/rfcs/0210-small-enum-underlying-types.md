# RFC 0210：窄底层枚举与关系模式

状态：原型。在 [RFC 0046](0046-open-domain-enums.md) 的开放值域枚举上接通 [RFC 0209](0209-small-integers.md) 的 sbyte／short／ushort；保持 C# 表面语法及现有所有权契约。

## 声明、常量与表示

~~~csharp
enum ParseState : sbyte { Error = -1, Ready = 0, Done = 2 }
enum Delta : short { Min = short.MinValue, Max = short.MaxValue }
enum WireCode : ushort { None = 0, Threshold = 60000 }
~~~

枚举默认底层类型仍为 int，也可显式选择 int、sbyte、byte、short 或 ushort。char／bool 不是有效底层类型；uint／long／ulong 尚未实现。底层声明使用受支持的预定义关键字。枚举保持独立类型身份，同底层的两个枚举不能隐式互换，也不能与底层整数建立跨类型 ref 别名。

| 底层类型 | 有效范围 | 大小／对齐 | Option<E> 大小 |
| --- | --- | --- | --- |
| sbyte | -128 至 127 | 1 B／1 B | 2 B |
| short | -32,768 至 32,767 | 2 B／2 B | 4 B |
| ushort | 0 至 65,535 | 2 B／2 B | 4 B |

全部底层位模式有效，包括未命名值、空枚举和重复成员别名。不能以“未声明成员”构造 niche；Option／可空沿现有显式标签规则。字段按底层对齐，数组／List 元素按实际宽度计量，不增加装箱对象或运行时类型对象。Rust 对照开放值域时采用对应整数的透明 newtype，不能把任意底层值传入 Rust 封闭判别枚举。

成员初值必须能按已有整数常量转换规则转换至底层类型。支持负值、前向引用和同枚举成员依赖；省略初值从前一成员加一，越过真实底层上界报 SHP3027。默认值为零，即使没有零成员。显式越界常量必须使用 unchecked；循环及既有依赖深度限制保持。

## 运算、转换与写回

令 E 的底层类型为 U，既有数值隐式转换可将偏移参数转换为 U，包括 byte → short／ushort、sbyte → short、char → ushort，以及范围内 int 常量。普通 int 变量不能凭运行时值在范围内隐式转换至窄底层。

- E + U、U + E、E - U、U - E 的结果为 E。
- E - E 的结果为 U，包含结果类型对应的窄化与溢出语义。
- E & E、E | E、E ^ E、~E 的结果为 E；同枚举有序比较和相等结果为 bool。
- 前后置增减及既有复合赋值继续保存目标位置、旧值和 RHS 的求值顺序，按 E 的底层类型写回。

此处 U - E 按项目固定 Roslyn 的实际绑定与执行验收。整数常量零还可参与枚举转换，可能改变减法选择的运算符，不能统一把零预先当作 U 偏移。例如对 short 底层的 Code：

~~~csharp
Code value = Code.Ready;
var first = value - 0;        // short：选择 Code - Code
var second = value - (short)0; // Code：选择 Code - short
var third = 0 - value;        // short：选择 Code - Code
~~~

若底层为 int，value - 0 的右侧已经是精确 int，结果是枚举。常量求值、运行时绑定和可空提升必须保留同一结果类型；引用、重载和泛型推断不能因只比较最后数值相同而丢失类型身份。

sbyte／short 枚举提升时符号扩展，ushort 枚举零扩展。默认／unchecked 运行时结果截断到实际底层宽度；checked 在截断前检查真实上下界，越界进入既有 panic 70。常量默认检查溢出，包含 E - E 的窄整数结果；位运算取反本身不会因 checked 新增溢出。枚举与现有整数及其他枚举之间的显式转换沿同样规则。

## 模式与已有组合

支持枚举的 <／<=／>／>= 关系模式，适用于已有 is、switch 语句／表达式和可空／Option／Result 负载模式入口。边界需要可隐式转换到输入枚举的有效编译期常量；其他枚举的成员不能只因底层相同而混用。关系模式与 and／or／not 沿现有集合运算组合，穷尽性按完整底层值域判断，包含负值和未命名值。

新增底层枚举可用于现有局部／成员常量、可选参数、字段、数组／List／Span、in/ref/out、foreach、Copy／unmanaged 泛型、记录相等／合成哈希及可空运算。静态只读视图序列化保留真实底层位模式，不将负码值误编码为 int 存储。适用的查询与分配规则保持；仅接受整数／bool 的标量搜索 API 不因此获得枚举比较器。

## 验证与边界

以固定 Roslyn 验证共同 C# 语义及实际结果类型，独立 HIR 执行器核对数值与资源，少量原生执行覆盖有符号读取、窄存储和 checked 失败。具体次数、失败修正与命令写入[进度](../进度.md)，示例见 [small-enums](../../examples/small-enums/README.md)。

本 RFC 不扩展直接 C 导出 ABI、枚举字符串格式化、Flags／成员属性或 Enum 标准库。不运行长时间性能校准，也不据布局和少量原生正确性宣称 Rust 性能／内存或相对 GC 的整体速度目标已达标。
