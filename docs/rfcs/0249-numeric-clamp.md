# RFC 0249：数值 Clamp 范围限制

状态：原型。接续 [整数 Math](0214-integer-math.md)、[目标位宽整数](0244-native-integers.md)和[浮点数学](0248-floating-math.md)，提供数值范围限制，当前原生目标仍为 Windows x64。

## 接口与绑定

`System.Math.Clamp(value, min, max)` 提供 byte、sbyte、short、ushort、int、uint、long、ulong、nint、nuint、float、double 的独立重载。三个形参和结果类型相同，参数名固定为 value、min、max。MathF 没有该接口；decimal、char 精确重载及泛型数值接口未在本 RFC 开放。char 可按普通隐式转换使用 Math 的可用整数重载。

上述十二类基本类型另支持 `类型.Clamp(value, min, max)`，接受三个按值实参，参数名相同；类型别名沿现有规则解析。nint／nuint 复用已有目标位宽解析，包括 System.IntPtr／System.UIntPtr 名称和别名。不能因此推断其他整数／浮点 CLR 全名均已开放。

Math 的方法声明位于嵌入的 `Runtime/Math.sp`，通过普通方法绑定处理重载、隐式转换、别名、命名空间／静态导入、方法组和受限泛型上下文。源码 Math 类型／命名空间和局部值继续按已有规则遮蔽，不向 CLR 转发，也不依赖 MathF 门面。

~~~csharp
using System;

int count = Math.Clamp(12, 0, 7);       // 7
float gain = float.Clamp(-2f, 0f, 1f); // 0
nuint limit = Math.Clamp(nuint.MaxValue, (nuint)0, nuint.MaxValue);
~~~

调用不是语言常量表达式，不能用于 const 或可选形参默认值。基本类型直接调用不接受泛型实参、ref／in／out、缺少或额外实参；普通具名参数检查拒绝重复名称、错误名称和乱序具名参数后的位置实参。基本类型 Clamp 方法组暂未开放；Math.Clamp 方法组沿普通重载处理。

## 数值与失败契约

按如下顺序决定结果：

1. 若 min > max，进入 Sharpest panic 70，不栈展开；固定 .NET 对照在该条件抛出 ArgumentException。
2. 若 value < min，返回 min。
3. 若 value > max，返回 max。
4. 其余返回原 value。

整数按真实符号与位宽比较，不通过相减实现检查，避免边界溢出。nint／nuint 依据目标位宽处理，与编译器宿主位宽无关。调用方 checked／unchecked 不关闭无效范围检查。

浮点比较使用有序 IEEE 语义。value 为 NaN 时，在范围合法或含 NaN 边界的情况下返回 NaN；若 min／max 都有序且 min > max，仍先 panic。min 为 NaN 时不会触发下界比较，但上界仍生效；max 为 NaN 时下界仍生效；两侧均为 NaN 时返回原 value。此接口没有把 NaN 边界归一化为无穷，也没有按 Rust clamp 的边界检查直接替换共同语义。

相等的边界合法。value 为正负零且数值处于区间内时保留它本来的符号，不通过 Math.Min／Max 的零符号选择改写。例如 Clamp(-0.0, +0.0, +0.0) 返回负零，Clamp(+0.0, -0.0, -0.0) 返回正零。无穷和次正规数沿相同比较处理，NaN 的跨运算载荷／符号继续不作稳定承诺。

全部实参按源码顺序各求值一次、完成目标类型转换并保存快照，再执行范围检查；逆序具名实参仍遵守源码次序。返回选择不能再次读取已被后续实参改变的原变量，也不能省略未选中边界实参的副作用。结果即使被丢弃也必须保留无效范围 panic；未执行分支不提前求值或报 panic。

## 中间表示与原生生成

基本类型 Clamp 绑定复用已有 HirLiftedOperation 的顺序快照、HirDeclare、HirBinary 和 HirConditional，不新增多参数表达式树或 Clamp 专用 LIR。Math 源码门面调用对应基本类型入口，保留普通方法与委托机制。

新增内部一元操作 PanicIfTrue：操作数必须是前端生成的 bool 范围条件，true 进入既有 panic 入口，false 返回 false。它作为显式快照初始化保持即使结果丢弃也执行检查；不是公开的用户断言 API，也不赋予用户源码特殊的 intrinsic 属性。解释器抛出 SharpestPanicException，LLVM 复用现有 EmitOverflowGuard；随后按现有整数 signed／unsigned 比较或浮点有序 fcmp 及条件分支选择结果。

不产生 Clamp 对象、装箱、托管调用、新拥有分配或额外外部数学函数。静态视图编码器不接纳带范围检查的快照表达式，初始化沿运行时路径，不绕过 panic 或扩大静态借用来源。默认不启用 fast-math、NaN 假设或正负零归一化。

## 验证与边界

短验证以固定 Roslyn／.NET 核对共同语义和结果类型，覆盖十二种类型、宽整数边界、NaN 及零符号、无穷／次正规数、具名参数与求值快照、别名／静态导入／方法组、遮蔽、非法调用、无效范围及零拥有分配。少量带10秒进程执行上限的 Release 原生用例检查正常结果、符号与无符号失败，以及 value 为 NaN 仍须先检查有序无效范围的情况。实际批次与失败修正写入[进度](../进度.md)，可运行输入见 [numeric-clamp](../../examples/numeric-clamp/README.md)。

Rust 继续是性能、内存及生成代码质量主对照；后续比较必须采用相同 NaN 边界与失败契约，不能直接比较行为不同的接口。短语义验证、普通标量表示与无新增分配不证明整体 Rust 性能／内存或相对 GC 速度目标已经达成。
