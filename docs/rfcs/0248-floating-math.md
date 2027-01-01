# RFC 0248：浮点 Math／MathF 与基础数学运算

状态：原型。在 [RFC 0245](0245-floating-point.md) 的 float／double 基础上接通常用数学 API，原生目标仍为 Windows x64。

## 接口与名称解析

| 调用 | 支持的精确形参 | 结果与参数名 |
| --- | --- | --- |
| Math.Min／Max | 两个 float 或两个 double，各自独立重载 | 保持形参类型；val1、val2 |
| Math.Abs／Sign | float 或 double，各自独立重载 | Abs 保持类型，Sign 返回 int；value |
| Math.Sqrt／Floor／Truncate | 一个 double | double；d |
| Math.Ceiling／Round | 一个 double | double；a |
| Math.BitIncrement／BitDecrement | 一个 double | double；x |
| MathF.BitIncrement／BitDecrement | 一个 float | float；x |
| float／double.BitIncrement、BitDecrement | 一个同类型值 | 保持类型；x |
| MathF.Min／Max | 两个 float | float；x、y |
| MathF.Abs／Sign／Sqrt／Floor／Ceiling／Truncate／Round | 一个 float | Sign 返回 int，其余 float；x |
| float／double.Abs、Sign | 一个同类型值 | Abs 保持类型，Sign 返回 int；value |
| float／double.Sqrt、Floor、Ceiling、Truncate、Round | 一个同类型值 | 保持类型；x |
| float／double.IsNegative | 一个同类型值 | bool；float 的参数为 f，double 的参数为 d |

Math／MathF 分别来自嵌入的 `Runtime/Math.sp` 和 `Runtime/MathF.sp`，通过普通源码类型与方法声明参与绑定。MathF 的单精度方法独立实现，不依赖 Math 是否被源码遮蔽。没有对应名称的编译不注入该门面，源码已声明同名 System 类型或命名空间时也不注入冲突声明。别名、命名空间／静态导入、方法组、泛型调用上下文、局部值及源码类型遮蔽沿普通名称解析处理，不向 CLR 静默转发。

调用沿已有隐式标量转换和普通重载规则；例如 Math.Sqrt(float值) 先提升为 double，MathF.Sqrt 保持单精度且不隐式接纳 double。实参按源码顺序各求值一次，再放入声明参数位置，逆序具名实参保持副作用顺序。基本类型静态调用只支持上述一个按值实参的非泛型形式；类型别名可写成 `using F = float;`，未开放 System.Single／System.Double 的 CLR 类型全名。

这些调用不属于语言常量表达式，不能用于 const 或可选形参默认值。包含新数学一元操作或 IsNegative 的集合初始化不会被静态视图编码器直接按操作数位模式编码，而是沿已有运行时初始化执行；未执行分支中的 Sign(NaN) 不得在编译时 panic。

## 数值与失败语义

Abs 清除符号，负零变为正零。Sign 对负数、两种零、正数分别返回 -1、0、1，无穷按其符号处理；NaN 进入 Sharpest panic，原生退出码70，不展开栈。固定 .NET 对照在该条件抛出 ArithmeticException。checked／unchecked 不改变这些方法的函数体契约。

Min／Max 任一输入为 NaN 时返回 NaN；NaN 的具体符号／载荷继续沿 RFC0245 不作稳定保证。对相等的两种零，Min 选择负零，Max 选择正零，与参数顺序无关；其他数值按对应精度比较。不能用忽略 NaN 或符号零的最小／最大值指令替代该契约。

Sqrt 返回对应精度平方根，负非零值产生 NaN，负零保留符号，正无穷仍为正无穷。Floor 朝负无穷取整，Ceiling 朝正无穷取整，Truncate 朝零取整，Round 使用最近值且中点取偶。取整结果仍是原浮点类型；NaN／无穷原样通过，有限的大整数保持原值，零保留其可观察符号。例如 Round(-0.5) 为负零，Round(2.5) 为2，Round(3.5) 为4，Ceiling(-Epsilon) 为负零。

IsNegative 读取符号位，负零也返回 true；NaN 的符号仍可观察，但不增加 NaN 载荷或符号跨运算稳定的承诺。它不同于 `< 0`，后者对负零为 false。

## 中间表示与原生生成

门面 Min／Max 使用普通比较、分类查询和条件表达式。基本类型一元数学调用降低为明确的 HIR／LIR 一元操作，解释器使用独立宿主 Math／MathF 路径。原生 Abs／Sqrt 使用 LLVM fabs／sqrt intrinsic；Sign 显式检查 NaN 后沿既有 panic 入口退出，其余情况比较并返回 int。IsNegative 直接读取浮点位模式符号。

四种取整共用每精度一个内部位拆分 helper，以常量 mode 区分。先处理大整数／NaN／无穷，再处理绝对值小于1的分支，其余按指数确定小数掩码，截断并按方向或中点奇偶调整整数。控制流保证动态移位量位于1到有效小数位数之间，避免 LLVM poison。符号独立保留；所有返回值仍直接使用 float／double。

helper 以 alwaysinline 形式生成，按 LIR 实际包含的操作声明 intrinsic 或相应精度的取整 helper。门面在前端按类型整体加载，未优化 IR 可能包含该门面的未调用方法；最终可达代码仍沿既有 LLVM 优化与链接清理流程处理。不会为了满足原始 IR 的文本断言而改变普通方法绑定。

取整不引入 CRT floor／ceil／trunc／round 调用或新的 CPU 指令集要求；没有数学对象、装箱、托管运行时或额外拥有分配。继续使用 RFC0245 的默认原生舍入环境约束，不启用 fast-math、重结合或乘加收缩。Sqrt 使用当前目标的 LLVM 降低，不承诺跨目标的 NaN 位模式一致。

## 验证与边界

短测试用固定 Roslyn／.NET 核对共同数值和绑定语义，覆盖正负零、NaN、无穷、次正规数、精度阈值、中点取偶、具名参数与求值次序、方法组、遮蔽、非法调用及资源配对。少量带10秒执行超时的 Release 原生程序使用固定边界和少量种子输入，与独立宿主结果核对，并验证 Sign(NaN) 的退出码；原生数学入口禁止内联，避免所有输入被编译期求值掩盖实现问题。

相关整数数学重载保持兼容：当 int／long DivRem 并存时，out var／out _ 不贡献输入转换排序，由已有输入选择更优重载；仅输出类型不同时仍须报歧义。输出变量的类型在选中声明后确定，不提前绑定为任意候选类型。

相邻可表示值 BitIncrement／BitDecrement 独立见 [RFC 0253](0253-floating-step.md)，包括 NaN 输入位模式、符号零及无穷端点；其原生实现使用整数位操作。Clamp 独立见 [RFC 0249](0249-numeric-clamp.md)，MathF 没有该接口。Round 的 digits／MidpointRounding 重载、三角函数、decimal／Half、完整泛型数值接口及完整数学 BCL 继续另行推进。基本类型数学方法组、浮点插值／格式化、更广外部 C ABI 和其他平台也不由本 RFC 自动开放。

示例见 [floating-math](../../examples/floating-math/README.md)，实际批次、失败修正与范围写入[进度](../进度.md)。Rust 仍是运行性能、内存和生成代码质量主对照；局部语义、严格 IR、无新分配及少量原生执行不构成整体性能或内存达标结论，也不证明对任意带 GC 程序更快。
