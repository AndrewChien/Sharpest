# RFC 0215：整数 Math.DivRem

状态：原型。接续 [RFC 0214](0214-integer-math.md) 的源码 Math 门面，提供当前整数类型的商／余数联合计算，复用已有元组、out 参数及除法错误路径。

## 接口与结果类型

| 调用形式 | 精确形参类型 | 返回与输出 |
| --- | --- | --- |
| DivRem(left, right) | byte／sbyte／short／ushort／int／uint／long／ulong，各类型独立重载 | (同类型 Quotient, 同类型 Remainder) |
| DivRem(a, b, out result) | int、int、out int；或 long、long、out long | 返回同类型商，result 为同类型余数 |

共八个元组重载和两个 out 重载；uint／long／ulong 接口分别沿 RFC0241／0242／0243 扩展。char 和混合整数沿普通隐式转换选择可用重载；返回类型由选中声明决定，不按接收目标重新窄化。元组可使用 Quotient／Remainder、Item1／Item2、解构及现有方法组／委托形式。

~~~csharp
using System;
int quotient = Math.DivRem(23, 7, out int remainder);
var pair = Math.DivRem(-23, 7);
// quotient=3，remainder=2；pair.Quotient=-3，pair.Remainder=-2。
~~~

参数名称属于调用契约：元组形式为 left／right，out 形式为 a／b／result，不能混用名称。完整／global限定、类型别名及静态导入沿原有规则。

## 数值与错误

商向零截断，非零余数与被除数同号，幅度小于除数。实现先计算商，再利用原始输入求余数；不以浮点或向下取整替代整数除法。

除数为零进入现有 panic。int 最小值除以 -1 在两种调用形式中也进入溢出 panic，即使调用方处于 unchecked。Sharpest 原生退出70，不展开栈；固定 C# 对照分别抛 DivideByZeroException／OverflowException。

sbyte／short 的元组重载沿固定 .NET10.0.10 的实际结果：最小值除以 -1 时商按窄位宽回绕为最小值，余数为0。窄类型先提升到int执行除法，再显式 unchecked 窄化商；不能将这条路径错误套用为 int 除法溢出。调用方 checked 不改变被调用源码函数的既定语义。

## 求值、输出与表示

全部实参按源码顺序各求值一次，再按声明顺序传入；具名乱序不改变源码副作用顺序。out 目标按现有调用规则建立，输入值先快照，因此 result 可覆盖原被除数或除数变量。内联 out var、已有局部、数组元素及丢弃沿用普通输出能力；out var／out _ 不贡献输入转换排序，由已有输入选择更优重载，只有输出类型不同时仍须报歧义。跳过调用仍不能读取未初始化输出。

元组是两个标量的 Copy 内嵌值，byte／sbyte 为2 B，short／ushort 为4 B，int／uint 为8 B，long／ulong 为16 B，分别按元素宽度对齐。不产生元组堆对象或装箱；调用者显式创建的数组等拥有输入仍按自身资源规则计算。

实现继续位于嵌入的 Runtime/Math.sp，作为普通源码重载参与原有 HIR／LIR／LLVM 路径，不增加 DivRem 专用 IR、隐藏异常运行库或CLR调用。源码中的联合计算不构成实际机器除法次数、代码大小或Rust性能相等的证明。

## 验证与边界

固定 Roslyn4.14.0／C#12 实际执行覆盖五种元组类型、混合／char提升、正负与边界、窄有符号回绕、out／解构／方法组、别名和静态导入。独立HIR核对数值、分配／释放和输入位置被输出覆盖；目标布局核对元素名字、字段类型及大小／对齐。原生正常、除零和int溢出路径各执行一次，均限时10秒，不展开原生配置矩阵。命令与实际范围见[进度](../进度.md)。

浮点没有 DivRem 重载，decimal 或异常展开能力继续独立推进；其他基础浮点数学见 [RFC 0248](0248-floating-math.md)，Clamp 见 [RFC 0249](0249-numeric-clamp.md)，BigMul 等 API 尚未接入。示例见 [integer-divrem](../../examples/integer-divrem/README.md)，本RFC不替代Rust性能、总体内存、编译速度或相对GC速度验收。
