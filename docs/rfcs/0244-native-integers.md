# RFC 0244：目标位宽整数 nint／nuint

状态：原型。落实根设计第 4.4 节的目标位宽整数，当前只支持既有 Windows x64 目标。Rust 对应标量为 `isize/usize`；类型布局和局部原生验证不构成运行性能、总内存或编译速度已经达标的证明。

## 类型与表示

`nint`、`nuint` 为独立的 Copy／unmanaged 整数类型，分别有符号和无符号；`System.IntPtr`、`System.UIntPtr` 的类型拼写映射到对应类型，可与类型别名、泛型及引用参数组合。源码中的同名类型和类型参数仍优先按已有名称绑定规则解析，转义标识符 `@nint/@nuint` 不作为原生整数关键字。

宽度由编译目标确定，不读取宿主的 `IntPtr.Size`。当前目标下大小和对齐均为 8 B，范围分别同 `long`／`ulong`，默认零，全部位模式有效，无整数 niche。LLVM 使用 `i64`，不增加装箱、标量分配或隐藏对象头。没有因此增加 32 位或其他平台支持；将来新增目标时必须同步调整布局、算术、转换和常量验收。

`MinValue/MaxValue` 和 `Size` 是目标已知的非语言常量成员，可在普通表达式中使用，不可用于 const 或要求常量的默认参数。`sizeof(nint/nuint)` 需要词法 unsafe 上下文，返回目标宽度的非语言常量查询。这里只支持上述基本成员与类型拼写，不实现完整 IntPtr/UIntPtr BCL、原始指针、fixed 或指针运算。

## 转换与运算

- `sbyte/byte/short/ushort/char/int` 可隐式转 `nint`，`nint` 可隐式转 `long`；`uint/long/ulong/nuint` 转 `nint` 需显式转换。
- `byte/ushort/char/uint` 可隐式转 `nuint`，适用非负 `int` 常量也可；`nuint` 可隐式转 `ulong`。一般有符号变量和 `ulong` 转 `nuint` 需显式转换。
- `nint/nuint` 之间不进行隐式转换，不因数值相同或当前均为 64 位而与 `long/ulong` 合并类型身份。引用参数仍须精确类型匹配。
- checked 转换先检查完整源值再截断或重新解释符号，运行失败 panic 70；unchecked 保留目标低位。

内建二元运算中，`nint` 与窄整数／int 产生 nint，与 uint／long 产生 long；与 ulong／nuint 不存在内建公共类型。`nuint` 与 byte／ushort／char／uint 或适用非负 int 常量产生 nuint，与 ulong 或适用非负 long 常量产生 ulong；一般有符号变量混合拒绝。内建原生整数二元候选只在至少一个输入已具有对应原生整数类型时参与；用户类型先隐式转换的既有固定宽度候选继续遵守共同 C# 规则。

普通加减乘、增减和 signed 取负按目标宽度回绕；checked 检查相应 signed／unsigned overflow，溢出 panic。除零、signed 最小值除以／取余于 -1 沿已有 panic 契约。有符号比较和除余与无符号版本分别生成相应指令。运行时位移计数仍要求 int，当前屏蔽低 6 位；nint 的 >> 符号扩展，>>> 补零，nuint 的两种右移均补零。nuint 不支持内建一元负号。

## 编译期常量

原生整数的可移植常量域分别限制在 int／uint 范围，不能把当前目标的完整 long／ulong 域写成可移植原生整数 const。支持范围内的字面量赋值、显式转换、默认零和常量运算；超出可移植域的表达式沿普通目标运算处理，要求常量的语境则拒绝。unchecked 不能把非可移植值变成语言常量。

常量计算保留固定 C# 编译器的原生整数规则，包括 32 位常量右移计数；例如 `(nint)1 >> 32` 为常量 1，而普通 nint 变量 1 右移 32 位在当前目标下为 0。左移只有结果无需截断且处于可移植域时才折叠，按位取反不作为语言常量。不得因为本轮已固定 x64 就把全部 native 运算视为 64 位常量算术，也不得将非可移植常量输入的合法运行时运算误报为常量溢出。

## 既有能力组合与边界

字段、记录、元组、泛型 unmanaged、可空、in/ref/out、数组／List／Span、只读视图、标量与位置模式及完整十进制插值复用已有能力。隐式数组／stackalloc 只在已有元素类型中选择适用公共类型，不凭空生成 long 来接受 nint 与 uint 元素。记录哈希沿 64 位高低 32 位异或规则，允许碰撞。

枚举底层仍只允许既有固定宽度整数，不接受 nint/nuint。数组长度与普通下标仍限既有 int/uint，Span／List 和 Index／Range 仍限 int；Main 仍返回 int/void，nint／nuint 按值参数与返回值的外部 C 导出由 [RFC 0250](0250-numeric-scalar-exports.md) 定义，相应缓冲区见 [RFC 0251](0251-numeric-buffer-exports.md)。内部 i64 布局不自动扩展外部 ABI。除下述 Clamp 外，Math 继续使用已有可隐式转换到的固定宽度重载。

目标位宽 Math.Clamp 与基本类型 Clamp 见 [RFC 0249](0249-numeric-clamp.md)，沿目标位宽比较并保留独立类型身份。

## 验证范围

使用固定 Roslyn 核对共同 C# 语义，以独立 HIR 执行器检查结果和资源配对；少量带超时的 Release 原生程序检查正常路径及 panic。生成代码检查只确认相应有符号／无符号 i64 和溢出 intrinsic，不替代 Rust 性能及内存验收。不运行长性能校准、历史回放或全量配置矩阵。

实际批次、失败修正和验证范围写入[进度](../进度.md)，用法见 [native-integers 示例](../../examples/native-integers/README.md)。浮点基础见 [RFC 0245](0245-floating-point.md)；更广 BCL、其他平台和完整 C# 数值兼容仍待实现。
