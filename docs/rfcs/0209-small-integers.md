# RFC 0209：8／16 位整数

状态：原型。补齐设计第 4.4 节的固定宽度整数与紧凑存储基础，使用 C# 既有关键字，不新增语法。

## 类型与布局

| Sharpest | 有效范围 | 大小／对齐 | Rust 对应标量 |
| --- | --- | --- | --- |
| sbyte | -128 至 127 | 1 B／1 B | i8 |
| short | -32,768 至 32,767 | 2 B／2 B | i16 |
| ushort | 0 至 65,535 | 2 B／2 B | u16 |

三者为独立的 Copy／unmanaged 值类型，默认值为零，支持 MinValue／MaxValue、局部／成员 const、参数默认值、字段、数组、List、Span／ReadOnlySpan、in／ref／out 及已有受限泛型。全部底层位模式有效，不提供整数 niche。Option／可空沿现有标记布局：Option<sbyte> 为 2 B，Option<short>／Option<ushort> 为 4 B；完整聚合布局仍考虑对齐与填充。

类型本身不引入运行时对象头或堆分配。数组／List 的缓冲区计量继续使用元素实际宽度；容器描述符、容量及分配器开销另计。紧凑布局不等于任意程序的总内存已经达到目标。

## 转换与运算

在现有 int／byte／char 基础上增加以下隐式转换，并支持其可空形式：

- sbyte → short、int。
- byte → short、ushort、int。
- short → int。
- ushort → int。
- char → ushort、int。

int 编译期常量可在范围内隐式转换到 sbyte／byte／short／ushort；不能凭值在范围内将普通 int 变量或其他窄整数常量任意互转。int 常量到 char 仍需显式转换。已有整数之间可显式转换；unchecked 截去高位并按目标符号解释，checked 在截断前检查上下界，越界进入现有 panic 70。默认常量溢出检查和最近词法 checked／unchecked 上下文保持。

sbyte／short 读取并提升到 int 使用符号扩展；byte／ushort／char 使用零扩展。普通整数一元／二元算术、位运算和移位先提升至 int，移位计数继续取低 5 位，不附加未证明的 LLVM 溢出假设。增减及复合赋值按目标类型写回；除移位外，预定义窄化复合赋值的右侧还须能隐式转换到目标。例如 short += byte 合法，short += int变量 被拒绝。checked 同时检查运算和最终窄化。

重载使用既有隐式数值转换排序；适用且没有精确类型优先时，sbyte 优先于 byte／ushort，short 优先于 ushort。引用实参仍要求精确类型，不能通过数值转换制造跨类型别名。

## 组合范围

已有标量模式、关系／逻辑模式与 switch 穷尽性使用真实有符号或无符号值域；不能将负数当成无符号区间优化。可空提升运算、提取、合并及增减沿既有单次求值和空负载规则。

数组／List／视图的已有操作可使用这些 Copy 元素。集合表达式的展开允许相同元素类型或现有隐式整数转换，例如 byte[] 展开为 short[]、char[] 展开为 ushort[]；每个元素按最终目标类型存储，不能只生成一个 int 临时值后跳过窄存储转换。

SequenceEqual、IndexOf、IndexOfAny(value0,value1) 和 List.IndexOf／Contains 扩展至这些类型，比较完整标量值。普通 C# 扩展方法调用可能需要显式窄化搜索常量，使固定 Roslyn 的泛型类型推断得到一致的元素类型。

字符串插值按固定十进制格式化 sbyte／short／ushort，负数保留符号；char 仍按字符码元编码。只读记录的相等与合成哈希使用实际标量数值与现有组合算法，不装箱。

以上补充此前相关 RFC 中仅列 int／byte／char／bool 的标量集合；其访问权限、所有权、求值顺序、分配与失败契约继续有效。

## 边界与验收

枚举底层现按 [RFC 0210](0210-small-enum-underlying-types.md) 支持 int／sbyte／byte／short／ushort；整数与这些枚举沿既有规则显式互转。按值数值 C 导出由 [RFC 0250](0250-numeric-scalar-exports.md) 开放，数值视图另见 [RFC 0251](0251-numeric-buffer-exports.md)，各数值 out 由 [RFC 0252](0252-numeric-copyout-exports.md) 定义。uint／long／ulong、浮点、完整整数 BCL API 和完整 FFI 待后续独立实现。

验收使用固定 Roslyn 验证共同 C# 语义，以独立 HIR 执行器核对数值与资源，以少量原生执行核对符号扩展、窄存储和 checked 失败。Rust 是布局、运行性能与代码生成的主要对照；本特性不进行耗时性能校准，也不宣称 Rust 性能／内存或相对 GC 的整体速度目标已达标。具体运行范围与失败修正记录在[进度](../进度.md)，示例见 [small-integers](../../examples/small-integers/README.md)。
