# RFC 0180：内建 checked 算术与溢出上下文

状态：原型。补齐现有整数、枚举及可空标量的内建溢出检查，沿用原生 panic 协议。运行性能、内存占用和生成代码质量仍以 Rust 为主要对照。

## 上下文与范围

支持 C# 形式的 `checked(expression)`、`unchecked(expression)`、`checked { ... }` 和 `unchecked { ... }`。嵌套时最近的词法上下文生效；未显式指定时，运行时整数加减乘与取负保持回绕。常量加减乘与取负默认检查溢出，越界需要显式 unchecked，不能因为默认运行时回绕而自动通过。

当前数值范围仍是 int、byte、char、int／byte 底层枚举及其已有可空形式，不新增 long、uint、浮点或其他数值类型。bool 的已有逻辑及位运算不取得数值转换能力。整数提升、适用运算、隐式转换和精确引用规则保持原契约。

| 内建操作 | checked 行为 |
| --- | --- |
| int 的加、减、乘、取负 | 结果超出有符号 32 位范围时 panic |
| byte／char 的普通算术 | 先按已有规则提升到 int，再检查该 int 运算 |
| 窄化到 byte／char 或 byte 底层枚举 | 检查目标底层范围，包含负数越界 |
| 前后置 ++／-- | 检查算术和写回窄化；后置仍须完成更新才返回旧快照 |
| 复合赋值 | 保存目标与旧值，计算并检查最终窄化，然后写回 |
| 适用的枚举算术 | 同时遵守底层运算与结果底层范围 |
| 可空算术、窄化和更新 | 非空路径检查；空路径按已有提升规则传播 null |
| 移位、位运算、比较 | 操作本身不因 checked 新增溢出检查；移位复合赋值的最终窄化仍检查 |

例如 byte 的 `value <<= 1` 可能在写回时越界，int 的 `value << 1` 仍按原有位运算规则执行。<<／>>／>>> 及相应复合赋值的移位计数继续屏蔽为低 5 位，逻辑右移见 [RFC 0182](0182-unsigned-right-shift.md)。除零、有符号最小值除以／取余 -1 沿既有协议始终 panic，不因 unchecked 变成未定义行为。

## 最近上下文、调用与位置

```csharp
int value = 256;
byte wrapped = unchecked((byte)checked(value)); // 转换在 unchecked 中，得到 0
byte failed = checked((byte)unchecked(value));  // 转换在 checked 中，进入 panic
```

上下文属于操作的语法位置，强制转换使用 cast 自身的位置，不能误用其操作数内部的上下文。运行时变量用于展示转换检查；常量窄化越界沿现有规则在编译期报告 SHP1004。

上下文不动态传播到被调用函数：`checked(Add(value))` 不会改变外部 Add 声明体内的普通加法。文本上位于 checked 块中的局部静态函数和无捕获 lambda 则沿其声明位置的词法上下文绑定；函数体可再用 unchecked 覆盖。泛型具体化复用相同语法上下文，用户运算符／转换的调用不会重写被调用声明体。

checked／unchecked 表达式保留内部表达式的位置性质，如 `Read(in checked(value))` 可以引用变量。显式强制转换产生值，即使源与目标类型相同，也不能借助包裹 checked 或括号变成显式 in/ref/out 的位置；省略 in 的临时值借用沿原有规则处理。本次调用实参检查不代表全部表达式分类已经完成健全性评审。

## 单次求值、可空与失败

目标接收者、索引和 ref 返回调用只求值一次，随后保存旧值、求右值并计算。发生溢出时不会执行该次最终写回；失败前已经执行的源码副作用不会回滚。借用、只读、确定赋值及地址保留规则继续生效。

可空二元运算依然从左到右求两侧，null 不跳过右侧副作用；仅跳过无需执行的底层算术与窄化。可空复合赋值和前后置更新继续保留旧值快照及原位置，详见 [RFC 0122](0122-lifted-scalar-operators.md) 和 [RFC 0123](0123-nullable-scalar-updates.md)。普通 bool 短路可跳过右侧整个 checked 表达式。

原生溢出沿现有 panic 终止进程，退出码为 70，不做 CLR 异常展开，也不承诺运行失败路径的析构清理。HIR 参考执行器抛出 SharpestPanicException，供语义测试观察。共同成功结果及溢出条件与固定 Roslyn 对照，OverflowException 与 panic 的处理方式是明确的迁移差异。

## 表示与生成代码

HIR 的一元、二元、赋值与增减，以及 LIR 的一元／二元指令携带 IsChecked 属性。复用现有节点、快照、数值转换和条件控制流，不增加堆包装、GC 或新数值 ABI。

LLVM 仅声明实际使用的 llvm.sadd／ssub／smul.with.overflow.i32，检查其溢出标志；取负使用带检查的 0 - operand。窄化先检查完整的 i32 输入，再执行 trunc；无符号上界比较同时拒绝负数。unchecked 路径继续使用普通回绕指令，不附加不成立的 nsw／nuw。区间分析保持保守，不把 checked 属性当成无条件范围证明。

## 边界与验证

用户 `operator checked` 与 checked 显式转换由 [RFC 0181](0181-user-checked-operators.md) 接续，普通配对、候选替换及泛型目标保持沿其契约执行。未实现 CLR OverflowException、try/catch 或通用栈展开，不新增全局检查编译开关。现有常量求值器支持的范围仍有限，本 RFC 不宣称完整 C# 常量表达式合法性检查；本次新增普通表达式的常量溢出诊断针对加减乘与取负，既有除法／余数失败处理保持原协议。

功能测试见 tests/Sharpest.Compiler.Tests/CheckedArithmeticTests.cs，覆盖共同值、运行时溢出、常量诊断、最近上下文、词法调用边界、可空更新、显式引用实参和 Dev／Release 原生退出码。[示例](../../examples/checked-arithmetic/README.md)展示成功路径。实际批次、失败修正与验证范围记在[进度](../进度.md)，不由功能验证推导总体性能或内存目标达标。
