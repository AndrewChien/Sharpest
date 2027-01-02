# RFC 0252：数值 out 的 C ABI 复制输出

状态：原型，当前目标为 Windows x64。关联根设计第 14.1–14.3 节，将 [RFC 0042](0042-copyout-int-exports.md) 的 out int 协议扩展到全部已实现数值类型，接续 RFC 0250／0251 的标量与视图边界。

## 类型与展开

导出函数支持 out byte、sbyte、short、ushort、char、int、uint、long、ulong、nint、nuint、float、double。每个参数按源码次序对应一个指向该类型存储的 C 指针，不传 CLR 引用、封装对象或聚合结果。例如 out long 对应 int64_t*，out nuint 对应 uintptr_t*，out char 对应 uint16_t*，out double 对应 double*。完整数值映射见 [RFC 0250](0250-numeric-scalar-exports.md)。

普通数值参数与数值／void 返回、全部数值视图可任意组合；视图仍展开为连续的指针及 int32_t 元素数量。全部实参共同遵守 Windows x64 固定参数调用约定，包括寄存器与栈位置。显式导出、唯一名称、public／internal static、无 Main 库编译要求不变。

~~~csharp
public static long Divide(long dividend, long divisor, out long remainder);
public static int Bounds(ReadOnlySpan<double> values, out double min, out double max);
~~~

~~~c
int64_t divide(int64_t dividend, int64_t divisor, int64_t *remainder);
int32_t bounds(const double *values, int32_t length, double *min, double *max);
~~~

## 指针验证与宿主责任

所有输出指针与视图描述符在进入源码函数、构造内部视图及访问任何外部存储前统一检查。每个 out 指针非 null，并满足输出类型的目标对齐：

| 输出类型 | 可写字节数 | 对齐 |
| --- | --- | --- |
| byte、sbyte | 1 | 1 B |
| short、ushort、char | 2 | 2 B |
| int、uint、float | 4 | 4 B |
| long、ulong、nint、nuint、double | 8 | 8 B |

形状非法进入 panic 70，即使参数仅被写常量或被优化为不需要内部槽，也不能跳过。对齐与访问宽度来自 TargetLayout／实际 Type，不能继续按 i32／align 4 处理所有输出。输出旧值不作为输入，不要求旧值已经初始化。

宿主须提供完整所需字节数的有效可写区域并保持到同步返回，遵守自身语言的存储、别名、固定和并发访问规则。非 null 与对齐不证明实际分配、权限或完整区域有效性。包装器不取得释放责任、不延长宿主对象寿命，也不接管或保存输出指针；托管宿主可使用匹配的 out 基本类型，或在存储有效且已固定时提供原始地址。char 以完整 UTF-16 码元传输，.NET 显式使用 out ushort，避免默认字符封送。

## 独立槽与顺序复制

包装器为每个源码 out 参数在 LLVM 入口块建立该类型的独立槽，按目标对齐传给源码函数。确定赋值、所有权和独占借用规则继续要求所有正常返回路径赋值，包括返回失败状态的路径；不能在初始化前读输出。开发态保持固定栈槽，发布态可内联或消除多余槽，不新增堆分配。外部指针不获得内部独占 out／noalias 契约。

源码函数正常返回后，按形参从左到右逐项读取槽并以其**真实类型和宽度**写入外部地址，完成后返回原标量结果。允许外部输出同址、部分重叠，以及覆盖只读输入视图背后的可写存储或可写视图；输出地址不参与视图之间的重叠限制。输入读取与源码视图写入全部先于输出复制发生，包装器不读输出旧值。

不同宽度的重叠遵守逐字节覆盖：后一个输出只改写自己的 1／2／4／8 字节，重叠部分采用后复制的位，未重叠字节保持先前内容。不能把不同类型同址的结果简单解释为“最后一个值替换整个大值”。源码内部看到的 out 位置始终独立，不等同于 C# 直接把同一位置作为多个引用实参传入。

整数保留完整位宽，浮点直接复制自身位模式，不经过 int 或 double 中转、不在边界归一化 NaN 或符号零；涉及算术时沿既有规则，不承诺所有计算保留 NaN 载荷。char 不验证代理项。panic 不正常返回，不保证执行复制或向宿主展开；正常业务失败仍复制明确赋好的输出。多个输出不是原子提交，普通导出函数失败不提供通用回滚。

## 边界与短验证

out整数底层枚举见[RFC 0323](0323-native-enum-abi.md)。仍不开放 out bool、可空、未标注结构／元组、拥有数组／集合／字符串或其他拥有类型；显式Sequential结构输出扩展见[RFC 0325](0325-sequential-native-struct-exports.md)，内部 Copy／unmanaged 或数值成员不自动构成外部稳定布局。数值／枚举ref／in导出另见[RFC 0324](0324-native-reference-exports.md)，沿直接同步借用而不改变本RFC的out复制协议。视图句柄的 ref／in／out、借用或聚合返回、任意外部函数导入和其他平台仍按既有边界。原始 out int 协议保持为本 RFC 的 4 B 特例。

短验证覆盖十三类型的精确槽、读写宽度、对齐与未开放形状；一个 Release DLL 检查完整位模式、哨兵、同址和输出覆盖尚需读取的输入、空输入正常失败、不同类型的部分重叠、浮点返回及 void 返回。少量独立短进程确认 1／2／4／8 B 输出的代表性 null／对齐失败，在任何输入读取或较早输出复制前退出70，执行设10秒上限。不展开旧保护页矩阵或长时间测量。

示例、C 头文件和 .NET 10.0.10 宿主见 [numeric-outputs](../../examples/numeric-outputs/README.md)，实际批次见[进度](../进度.md)。Rust 仍是运行性能、内存及生成代码质量主对照；宿主调用和短语义检查只验证功能，不代表整体目标或相对 GC 速度达标。
