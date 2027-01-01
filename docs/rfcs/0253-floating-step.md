# RFC 0253：浮点相邻可表示值

状态：原型。在 [RFC 0245](0245-floating-point.md) 与 [RFC 0248](0248-floating-math.md) 的浮点类型和数学门面上，提供相邻可表示值查询，原生目标仍为 Windows x64。

## 接口与绑定

| 调用 | 精确形参 | 返回值 |
| --- | --- | --- |
| Math.BitIncrement／BitDecrement | double x | double |
| MathF.BitIncrement／BitDecrement | float x | float |
| double.BitIncrement／BitDecrement | double x | double |
| float.BitIncrement／BitDecrement | float x | float |

每个调用只有一个按值参数，支持 `x:` 具名实参，参数按源码求值一次。沿用已有隐式标量转换；Math.BitIncrement(float值) 先提升为 double，MathF.BitIncrement 不隐式接纳 double。checked／unchecked 不改变浮点边界行为。

Math／MathF 继续由嵌入的 Sharpest 源码门面实现，参与普通别名、命名空间导入、静态导入、方法组和源码遮蔽。基本类型可使用 `using F = float;` 一类已有别名，基本类型静态方法组及 System.Single／System.Double 的 CLR 全名仍未开放。没有泛型重载，也不接纳 ref／in／out。

泛型调用遵守 [RFC 0254](0254-numeric-call-inference.md) 的数值下界与精确依据合并。例如 `Apply<T>(Func<T,T> f, T x)` 在 next 为 `Func<double,double>` 时可使用 `Apply(next, 1)`，推断 T 为 double；`Apply(next, 1d)` 或显式 `Apply<double>(Math.BitIncrement, 1)` 也保持可用。完整泛型数值接口及基本类型数学方法组不因此开放。

这些调用不是语言常量表达式，不能用于 const 或可选形参默认值。静态视图编码器不将新一元操作误当作恒等操作；包含它们的集合初始化使用既有运行时路径。

## 数值语义

BitIncrement 朝正无穷方向移动至相邻可表示值，BitDecrement 朝负无穷方向移动。步长由输入附近的精度决定，不等于统一加减 Epsilon，也不等于给原始无符号位模式始终加减同一个数。

| 输入 | BitIncrement | BitDecrement |
| --- | --- | --- |
| 正零或负零 | 正 Epsilon | 负 Epsilon |
| 正 Epsilon | 下一个正次正规数 | 正零 |
| 负 Epsilon | 负零 | 下一个更小的负次正规数 |
| MaxValue | 正无穷 | 相邻的较小有限值 |
| MinValue | 相邻的较大有限值 | 负无穷 |
| 正无穷 | 正无穷 | MaxValue |
| 负无穷 | MinValue | 负无穷 |
| NaN | 原输入位模式 | 原输入位模式 |

float 和 double 分别按 IEEE binary32、binary64 的实际位宽操作，跨次正规数／正规数边界同样移动一步。对 NaN，这两个操作直接保留其输入的符号、载荷和 quiet／signaling 位；这一承诺限定于本调用收到的位模式，不扩大其他算术、精度转换或外部浮点环境的 NaN 稳定性承诺。

## 中间表示与原生生成

基本类型调用降低为 HIR／LIR 的 FloatBitIncrement、FloatBitDecrement 一元操作，门面仍走普通源码函数。解释器按输入精度直接恢复 float 或 double，调用宿主 MathF／Math 后转回对应宽度的位容器；float 不经 double 中转，避免提前改变 NaN 位模式。

原生按 LIR 实际使用精度各生成一个内部 step helper，以布尔方向参数共享逻辑。helper 使用 bitcast、整数掩码、整数比较、xor、select 和未附加 nsw／nuw 的模加法：非零有限数根据符号及方向选择原始位模式加一或减一；两种零单独选择带方向符号的 Epsilon；NaN 与方向端点无穷选择原输入。相反方向的无穷自然移动到有限极值。

helper 标记 alwaysinline、nounwind、willreturn、memory(none)，没有动态移位或浮点运算／比较。整数回绕是已定义的中间步骤，即使未选中分支发生位模式回绕也不引入 poison。不会引入外部数学函数、堆分配或新的 CPU 指令集要求。门面按类型整体加载可能使未优化 IR 带有未调用函数，最终可达代码仍沿既有 LLVM 优化与链接清理流程处理。

## 验证与边界

必要的短验证涵盖两精度的符号零、次正规数、1附近、有限极值、无穷、NaN、精确返回类型、具名参数、单次求值、方法组／泛型／别名／静态导入／遮蔽，以及非法签名和非语言常量限制。解释器直接位级用例另核对正负 quiet／signaling NaN 原样返回。

一个 Release 原生 DLL 暴露四个相邻值函数，使用固定边界和少量固定种子输入逐位核对独立宿主结果，实际调用保留为动态输入。IR 检查限定两个 helper 的整数实现及初始化回退，不用源码中的常量结果替代原生输入验证。

示例见 [floating-step](../../examples/floating-step/README.md)，具体执行范围及失败修正在[进度](../进度.md)记录。Rust 仍是运行性能、内存及生成代码质量的主对照；宿主 .NET 用于共同数值语义和互操作正确性验证。这些短检查不构成整体性能、内存、编译速度或相对 GC 速度达标结论，长性能校准和全量回归留待相应阶段。
