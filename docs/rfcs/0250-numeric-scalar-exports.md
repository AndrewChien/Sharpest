# RFC 0250：数值标量的 C ABI 导出

状态：原型，当前原生目标为 Windows x64。关联根设计第 14.1–14.3 节，扩展 RFC 0041／0042／0043／0088／0103 的导出标量范围。

## 类型与签名

导出函数的按值参数与按值返回值支持下表中的全部十三种数值类型；返回值另可为 void。沿用显式 `--export name=Full.Type.Method`，导出名须为唯一 ASCII 标识符，目标须为名称唯一、可访问的 public／internal static 方法。库不要求 Main，不自动导出其他方法，不采用 Rust 内部 ABI 或 CLR 方法 ABI。

| Sharpest | C 边界类型 | LLVM 标量 | 当前目标位宽 |
| --- | --- | --- | --- |
| byte | uint8_t | i8 | 8 |
| sbyte | int8_t | i8 | 8 |
| short | int16_t | i16 | 16 |
| ushort | uint16_t | i16 | 16 |
| char | uint16_t | i16 | 16 |
| int | int32_t | i32 | 32 |
| uint | uint32_t | i32 | 32 |
| long | int64_t | i64 | 64 |
| ulong | uint64_t | i64 | 64 |
| nint | intptr_t | i64 | 64 |
| nuint | uintptr_t | i64 | 64 |
| float | float | float | 32 |
| double | double | double | 64 |

C 整数名称来自 `<stdint.h>`。nint／nuint 按编译目标选择位宽，不按编译器宿主选择；尚未开放其他目标。Windows x64 的 C `long` 不能替代此表的 int64_t。char 表示完整 UTF-16 码元，包括零与未配对代理项，无转码或合法性过滤；.NET 委托／P/Invoke 使用 ushort 显式承载，不能依赖默认 char 封送。

标量逐项按声明类型传输，不经过 int 中转、不执行隐式边界转换、不封装为对象或聚合。内部计算仍遵守各数值类型既有的符号扩展、零扩展、溢出、精度和 panic 规则；同宽整数使用相同 LLVM 位宽不抹去源码的 signed／unsigned 语义。

## 调用约定与组合

使用 Windows x64 默认 C 调用约定，固定参数，不引入 varargs／vectorcall。由 LLVM 目标后端分配整数寄存器、浮点寄存器与栈位置；包装器保留真实 i8／i16／i32／i64／float／double 参数、内部调用和返回类型。窄整数只依赖约定位宽内的位，不要求宿主将寄存器其余高位清零或符号扩展，不额外引入 signext／zeroext 属性。此规则不推广到未经实现的其他平台 ABI。

可与既有只读／可写数值视图和数值 out 任意按源码次序组合；十三种数值视图见后续 [RFC 0251](0251-numeric-buffer-exports.md)。每个视图继续展开为连续的指针及有符号 32 位元素长度；展开后的全部参数统一遵守 Windows x64 实参位置规则，包括超过四个 C 实参、浮点与整数穿插及视图跨越寄存器／栈边界的情况。

既有视图形状、范围回绕、重叠、同步借用、稳定存储和固定责任继续有效。数值 out 按 [RFC 0252](0252-numeric-copyout-exports.md) 要求非空且满足目标类型对齐，函数内独立槽，全部输入读取后在正常返回时按形参顺序复制；标量返回类型可为任一表内类型或 void。导出包装器不为外部指针增加 noalias，也不提供指针有效性证明或任意失败回滚。

~~~csharp
public static double Transform(ReadOnlySpan<int> source, double scale,
    Span<int> destination, float bias, out int written);
~~~

对应 C 声明：

~~~c
double transform(const int32_t *source, int32_t source_length, double scale,
    int32_t *destination, int32_t destination_length, float bias, int32_t *written);
~~~

## 浮点与边界

float／double 按各自 IEEE 位宽传入与返回，不新增边界舍入、NaN 归一化或零符号归一化。只传回原值的包装器不执行浮点运算；涉及算术时继续遵守 RFC 0245／0248／0249 的规则，不据此承诺所有计算都保留 NaN 载荷。宿主调用期间须提供原型要求的默认浮点环境，不得开启次正规数归零或依赖本项目尚未支持的动态舍入环境。

整数底层枚举的标量、返回及输出扩展见[RFC 0323](0323-native-enum-abi.md)。本 RFC 不开放 bool、可空、元组、struct、class、string、拥有数组／集合／委托、借用返回，或非数值引用参数；数值／枚举in/ref导出扩展见[RFC 0324](0324-native-reference-exports.md)。数值视图另由 [RFC 0251](0251-numeric-buffer-exports.md) 定义，元素范围不自动扩展至其他 Copy／unmanaged 类型。数值成员组成的聚合不因成员已开放就自动拥有稳定外部布局；显式Sequential结构的引用／视图导出另见[RFC 0325](0325-sequential-native-struct-exports.md)，不开放聚合按值参数或返回。Main 仍只返回 int／void，用户源码原始指针和任意外部函数导入不在本 RFC 范围。

## 实现与短验证

导出准入复用 NumericTypes.IsNumeric，包装器三个标量位置（参数声明、内部调用、返回）统一使用实际 Type，不新建数值运行时、分配路径或外部数学依赖。

短验证检查十三种精确类型的包装器和未开放形状拒绝，再以一个 Release DLL 供 .NET 宿主实际调用，核对完整位宽边界、窄整数参与计算时的符号／零扩展、浮点特殊值的直接往返、十个混合实参及视图／out int 组合。可运行示例见 [numeric-exports](../../examples/numeric-exports/README.md)，实际批次与失败修正写入[进度](../进度.md)。不需要旧基准归档、Rust 工具链、保护页矩阵或长时间测量作为普通构建依赖。

Rust 仍为运行性能、内存与生成代码质量的主对照；.NET 宿主在此验证 C ABI 调用正确性。本 RFC 的短验证不代表整体性能、内存、编译速度或相对 GC 速度目标达成。

调用约定依据 Microsoft 的 [x64 calling convention](https://learn.microsoft.com/en-us/cpp/build/x64-calling-convention?view=msvc-170)，现有缓冲区与输出细节仍以 RFC 0041／0042／0043／0088／0103 为准。
