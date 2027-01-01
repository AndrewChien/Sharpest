# RFC 0255：浮点原始位转换

状态：原型。落实根设计 §4.4 的数值表示与 C# 迁移目标，在 [RFC 0245](0245-floating-point.md) 的 float／double 基础上提供显式位转换，原生目标仍为 Windows x64。

## 接口与语义

System.BitConverter 开放以下八个普通静态方法，每个方法只有一个按值参数，名称均为 value：

| 方法 | 形参 | 返回值 |
| --- | --- | --- |
| SingleToInt32Bits | float value | int |
| SingleToUInt32Bits | float value | uint |
| Int32BitsToSingle | int value | float |
| UInt32BitsToSingle | uint value | float |
| DoubleToInt64Bits | double value | long |
| DoubleToUInt64Bits | double value | ulong |
| Int64BitsToDouble | long value | double |
| UInt64BitsToDouble | ulong value | double |

方法在相同位宽的整数与浮点表示之间保留全部位模式，不作数值转换。SingleToUInt32Bits(1f) 得到 0x3f800000u；UInt32BitsToSingle(1u) 得到 float.Epsilon。有符号整数版本使用相同位模式的补码解释，SingleToInt32Bits(-0.0f) 得到 int.MinValue。checked／unchecked 不改变位转换本身的行为；调用前的普通实参转换仍服从已有规则。

正负零、次正规数、有限值、无穷和 NaN 的符号、载荷及 quiet／signaling 位均保留。该保证针对方法收到或构造的位模式，不保证普通算术、比较或精度转换之后仍保留 NaN 的原始表示。与 [RFC 0253](0253-floating-step.md) 的相邻值查询组合时，后者也保留输入 NaN 的全部位。

Rust 语义对照选用 f32／f64 的 from_bits／to_bits；有符号整数入口额外按同宽整数位模式解释。性能、内存及最终机器码仍以 Rust 为主对照，接口映射和局部位转换验证本身不构成整体目标达标。

## 普通绑定与边界

支持已有命名空间／类型别名、普通／全局静态导入、完整限定名、方法组、受限泛型推断和源码遮蔽。value: 具名实参按源码顺序求值一次。实参可使用现有隐式数值转换；例如 SingleToInt32Bits(1) 先把1数值转换为 float，再读取位模式。double 不隐式窄化为 float。方法组继续要求既有精确签名，不因调用可转换而自动生成数值适配器。

调用不是语言常量表达式，不能用于 const 或可选形参默认值。包含调用的只读视图初始化走现有运行时路径，不加入静态数据编码白名单。没有泛型 BitConverter 重载，也不接纳显式 in／ref／out 参数。

本 RFC 不开放 GetBytes、字节数组转换、IsLittleEndian、完整 BitConverter、指针重解释或通用 Unsafe.BitCast。这里返回的是整数位模式，不建立字节序或外部序列化协议。

## 实现

嵌入资源 Runtime/BitConverter.sp 以普通 Sharpest 语法声明门面，占位体由编译器在绑定时替换。编译器只登记其实际载入的嵌入 AST 方法对象身份，合成 HIR BitCast 及对应返回语句；源码文件路径、同名类型或同名用户方法不能获得该特殊函数体。用户声明 System.BitConverter 类型或同名命名空间时沿既有遮蔽路径，不注入该门面，也不开放用户 extern。

解释器直接处理现有 long 位容器：int 结果恢复32位符号扩展，uint／float 结果保留低32位并零扩展，64位结果原样保留。不经过宿主 float 到 double 中转或 NumericTypes.Decode，避免在位转换中改写 signaling NaN。

LLVM 直接生成 float 与 i32、double 与 i64 之间的 bitcast，不生成整数／浮点数值转换、外部数学调用、装箱或堆分配。跨 CPU 寄存器类别可能需要实际移动指令；LLVM bitcast 不等于最终机器码一定零指令。门面按类型整体加载，未优化 IR 可能带有未调用函数，最终沿既有优化与链接清理流程处理。

## 必要短验证

共同语义用例检查八个 API 的表示与边界、绑定、资源计数和非法调用；NaN 输入通过禁止内联的整数 helper 动态提供。本机 .NET JIT 的单精度 signaling NaN 直接常量路径可能设置 quiet 位，因此 Sharpest 另保留直接常量的独立位保留用例，不以该 JIT 常量行为覆盖本 RFC 的明确契约。

一个 Release 原生 DLL 暴露八个入口，用固定边界和少量固定种子动态位模式分别验证编码与解码，避免仅检查往返掩盖同向错误。HIR／IR 检查限定八个位转换、无数值转换及静态视图回退；门面加载与相邻值查询使用少量既有短回归。

可运行用法见 [float-bits](../../examples/float-bits/README.md)，实际批次、中间失败和验证范围记于[进度](../进度.md)。不追加长性能校准、完整历史回放或旧原生矩阵，也不据此宣称完整语言、Rust 性能／内存或相对 GC 速度已经达标。
