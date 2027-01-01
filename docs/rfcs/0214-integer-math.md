# RFC 0214：整数 System.Math API

状态：原型。接续现有整数、方法重载和源码运行库能力，提供常用 System.Math 名称的 Sharpest 实现，减少数值模块的手工改写。它不是 BCL 程序集引用。

## 当前接口

| 方法 | 精确形参类型 | 返回类型 |
| --- | --- | --- |
| Min(val1, val2)／Max(val1, val2) | 两个 byte／sbyte／short／ushort／int，各类型独立重载 | 与形参相同 |
| Abs(value) | sbyte／short／int，各类型独立重载 | 与形参相同 |
| Sign(value) | sbyte／short／int，各类型独立重载 | int |
| [DivRem(left, right)／DivRem(a, b, out result)](0215-integer-divrem.md) | 现有整数元组重载／int 输出重载 | 商／余数元组或 int 商与 out int 余数 |

沿用普通方法的隐式转换、重载选择和结果类型。char 没有单独重载，可使用已有隐式转换；byte／ushort／char 调用 Abs／Sign 时也选择可用的较宽重载。混合类型不按接收目标强行窄化；整数常量又可隐式窄化时，候选可能互有更优实参而产生歧义，需要显式转换选定形参类型。

~~~csharp
using System;
short gain = -4;
int sign = Math.Sign(gain);
short magnitude = Math.Abs(gain);
byte low = Math.Min((byte)3, (byte)7);
~~~

Min／Max／Abs／Sign 的参数名为 val1／val2 或 value，可用现有具名实参；所有实参按源码顺序各求值一次，再传递到形参位置。方法组、委托及泛型调用上下文沿用普通重载入口。调用不属于 C# 常量表达式，不能用于 const 或常量参数默认值。

## 数值与错误语义

Min／Max 比较真实符号及位宽，返回相应参数值。Sign 返回 -1、0 或 1。Abs 对非负值原样返回，对负值取绝对值；sbyte／short／int 的最小值没有同类型可表示的绝对值，即使调用方处于 unchecked 也进入现有溢出 panic。Sharpest 原生 panic 退出码为70，不展开栈；固定 C# 对照在此路径抛出 OverflowException。

不依赖调用方的 checked／unchecked 上下文改变函数体语义，沿已有普通函数契约。比较和取符号不分配内存；Abs 的保护使用既有 checked 运算，未添加数值专用 GC、对象或异常运行库。

## 名称、来源与构建

实现位于编译器嵌入的 Runtime/Math.sp，以普通 static class System.Math 和具体方法声明进入自有前端，诊断源路径为 <sharpest-runtime>/Math.sp。复用既有 HIR、LIR、LLVM、内联和链接路径，不增加运行时方法表或托管调用。

源码包含标识符 Math 时保守准备该门面；没有该标识符的编译不加载这组声明。提供这组声明不等于绕过名称解析：非限定 Math 需要相应导入，支持已有完整／global::限定、命名空间和类型别名、普通／全局静态导入。局部值、源码类型和命名空间仍按原规则遮蔽；源码已声明 System.Math 类型或命名空间时不注入冲突门面，也不为缺失的源码成员回退到内建实现。

声明本身不依赖 CLR，生成代码仍是当前独立原生目标。源码实现及宿主嵌入资源参加正常编译器构建；无须向用户命令另加 Math.sp。

## 验证与边界

共同接口用固定 Roslyn4.14.0／C#12实际执行对照，覆盖现有整数与char的混合重载、结果类型、边界、正负及零、别名／静态导入／方法组、参数次序及名称遮蔽。独立HIR执行核对数值和零分配；原生正常与Abs最小值路径分别核对退出0／70，执行各限时10秒。命令、计数和时间见[进度](../进度.md)，可运行输入见 [integer-math](../../examples/integer-math/README.md)。

uint／long／ulong 重载分别见 RFC0241／0242／0243，DivRem 见 [RFC 0215](0215-integer-divrem.md)；浮点重载、MathF、平方根及基础舍入见 [RFC 0248](0248-floating-math.md)。数值范围限制见 [RFC 0249](0249-numeric-clamp.md)。decimal、BigMul、带精度／模式的舍入、三角函数及其余数学 API 尚未接入，未知成员明确拒绝；不会因 System.Math 名称可解析就静默转发 BCL。

本RFC只声明这些接口和局部资源行为，不以功能正确性、源码条件表达式或零分配替代Rust运行性能、总体内存、编译速度或相对GC速度的验收。
