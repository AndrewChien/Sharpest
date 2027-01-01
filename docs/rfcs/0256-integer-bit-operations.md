# RFC 0256：整数位统计、循环移位与二次幂

状态：原型。落实根设计 §4.4 的整数语义和静态原生生成，在已有 uint／ulong／nint／nuint 基础上提供位图、数值处理与容量计算工具；原生目标仍为 Windows x64。

## 接口

System.Numerics.BitOperations 开放以下八组普通静态方法，共30个重载：

| 方法 | value 类型 | 其他形参 | 返回值 |
| --- | --- | --- | --- |
| PopCount | uint／ulong／nuint | 无 | int |
| LeadingZeroCount | uint／ulong／nuint | 无 | int |
| TrailingZeroCount | int／uint／long／ulong／nint／nuint | 无 | int |
| RotateLeft／RotateRight | uint／ulong／nuint | int offset | 与 value 同类型 |
| Log2 | uint／ulong／nuint | 无 | int |
| IsPow2 | int／uint／long／ulong／nint／nuint | 无 | bool |
| RoundUpToPowerOf2 | uint／ulong／nuint | 无 | 与 value 同类型 |

所有参数均按值传递，名称为 value 和 offset。沿已有重载与隐式转换规则选择接口，不新增有符号到无符号的隐式变量转换。方法组保持精确签名；PopCount(uint) 返回 int，而非 uint。

## 位与边界

PopCount 返回置一位数；LeadingZeroCount／TrailingZeroCount 分别返回从高位／低位起的连续零位数，零输入返回值的位宽。带符号的 TrailingZeroCount 按同宽补码位模式统计，负值不会被当成无效输入，最小值的结果为位宽减一。

RotateLeft／RotateRight 在相应位宽内循环移动全部位，offset 按位宽取模；0、整倍位宽、负值和 int.MinValue／MaxValue 均有定义。旋转不丢弃移出的位，不产生溢出或负偏移 panic。

Log2 对非零输入返回以2为底的对数向下取整，对零明确返回0。IsPow2 只对正的二次幂返回 true，零和所有有符号负值返回 false。RoundUpToPowerOf2 对正输入返回不小于它的最小可表示二次幂；零输入及超过最高可表示二次幂的输入返回0。checked／unchecked 不改变这些 API 本身的行为；调用前表达式仍按调用者的词法上下文执行。

nint／nuint 的位宽沿目标布局，当前 Windows x64 为64位；解释器按目标位宽选取 uint／ulong 位计算，不使用宿主进程 IntPtr.Size 决定语义。

## 绑定与实现

System.Numerics 是已知内建命名空间，允许尚未调用任何方法的普通／全局导入和命名空间别名。BitOperations 门面本身按实际标识符使用加载，参与普通类型／命名空间别名、静态导入、完整限定名、方法组、受限泛型及源码遮蔽。具名实参依源码顺序求值一次，再按形参位置传递。用户声明同名类型或命名空间时不注入门面。

Runtime/BitOperations.sp 以普通源码提供门面。计数和旋转的18个声明使用占位体，编译器只对其实际载入的嵌入 AST 方法对象合成三个一元计数操作和两个二元旋转操作；伪造源码路径或同名用户方法不能获得 intrinsic。IsPow2、Log2 和 RoundUpToPowerOf2 的其余12个重载使用普通源码体，短路／范围检查后执行已有算术、位运算和移位。

LLVM 按实际 LIR 操作和位宽去重声明 ctpop、ctlz、cttz、fshl、fshr。ctlz／cttz 的 is_zero_poison 明确为 false，零输入返回位宽。64位计数结果收窄为 int，范围为0至64。旋转使用相同值的两份输入调用 funnel shift，64位偏移先从 i32 零扩展；因2的32次幂可被32和64整除，负偏移位模式的扩展仍保留所需模余数。所有偏移均由 intrinsic 的模语义处理，不生成可能以位宽或负数直接移位的未定义路径。

不增加堆分配、装箱、外部 BCL 调用或强制 CPU 扩展。LLVM 按既有目标配置选择合法指令；intrinsic 不代表每种目标上都只有一条指令。门面按类型整体加载可能使未优化 IR 包含未调用方法，最终仍经已有优化和链接清理流程处理。

调用不是语言常量，不能用于 const 或可选形参默认值。包含调用的只读视图初始化沿运行时路径，不加入静态数据编码白名单。本 RFC 不开放完整 System.Numerics、BigInteger、CRC、硬件专属 intrinsic、泛型数值接口或基本整数类型的同名静态 API。

## 验证与主对照

必要短检查覆盖全部签名、零／全一／高位／负整数、容量上限、极端偏移、checked、具名单次求值、导入／方法组／泛型／遮蔽及非法接口。一个 Release 原生 DLL 暴露30个实际入口，以固定的少量动态位模式和偏移分别核对各接口，不依赖源码常量折叠结果。IR 检查零计数标志、五类 intrinsic、按需加载和静态视图回退。

Rust 仍是运行性能、内存及最终生成代码质量的主对照；位统计与旋转对应 count_ones、leading_zeros、trailing_zeros、rotate_left／rotate_right。后续二次幂与对数对照须显式统一零输入和失败协议，不能直接把接口名相近当成边界等价。.NET 只用于共同数值语义与 C ABI 正确性检查，本轮不执行长性能校准或全量历史回放。

示例见 [bit-operations](../../examples/bit-operations/README.md)，实际批次与验证范围见[进度](../进度.md)。局部 IR 与正确性检查不构成整体性能、内存或编译速度达标。
