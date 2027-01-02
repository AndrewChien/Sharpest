# RFC 0251：数值缓冲区的 C ABI 导出

状态：原型，当前目标为 Windows x64。关联根设计第 14.1–14.3 节，接续 RFC 0103／0250，让宿主向原生计算库直接提供全部已实现数值类型的连续存储。

## 类型与展开

按值 `Span<T>` 与 `ReadOnlySpan<T>` 的 T 支持 byte、sbyte、short、ushort、char、int、uint、long、ulong、nint、nuint、float、double。函数的普通标量参数与返回值继续遵守 [RFC 0250](0250-numeric-scalar-exports.md)，数值 out 扩展见 [RFC 0252](0252-numeric-copyout-exports.md)。导出选择、唯一名称、public／internal static 和无 Main 库编译要求不变。

每个视图按源码次序展开为连续的指针及 int32_t 元素数量，不传内部 Span 聚合。只读视图对应 const T*，可写视图对应 T*；T 的 C 名称见 RFC 0250 映射，例如 long 使用 int64_t、nuint 使用 uintptr_t，char 使用 uint16_t。当前目标的元素大小与对齐如下：

| 元素 | 大小 | 对齐 |
| --- | --- | --- |
| byte、sbyte | 1 B | 1 B |
| short、ushort、char | 2 B | 2 B |
| int、uint、float | 4 B | 4 B |
| long、ulong、nint、nuint、double | 8 B | 8 B |

存储为当前目标的小端表示。float／double 使用各自 IEEE 位宽，允许 NaN、无穷、正负零和次正规数；边界传输与元素复制不进行数值转换或载荷归一化。涉及算术时仍按已有浮点规则和默认环境执行，不承诺所有运算保留 NaN 载荷。所有 char 位模式均为合法码元，不校验代理项。元素指针不是一般用户源码指针功能。

~~~csharp
public static double Scale(ReadOnlySpan<float> source, Span<double> destination,
    double gain, float offset, out int written);
~~~

对应边界：

~~~c
double scale(const float *source, int32_t source_length,
    double *destination, int32_t destination_length,
    double gain, float offset, int32_t *written);
~~~

展开后的整数、指针、float 与 double 参数一并遵守 Windows x64 固定参数调用约定，包括超过四个 C 实参的情况。宿主必须使用相符的元素类型与数量，包装器不猜测来源内存的类型或字节长度。

## 描述符、范围与别名

进入源码函数、构造内部视图及访问任何外部存储前统一检查：

1. 每个视图长度非负；正长度要求非 null 指针。null 加零长度表示空视图。
2. 非 null 指针满足目标元素对齐，**零长度也不例外**；对齐掩码由元素 TargetLayout 得到，不能沿用 char／int 的固定白名单。
3. 数值 out 指针非 null 且满足输出类型的目标对齐，详见 RFC 0252。
4. 含任一可写视图，或含 byte／char 之外任一数值元素视图时，检查全部视图的半开字节范围 `[address,address+length*elementSize)` 不发生无符号 64 位回绕。长度先扩展为 i64，再乘 1／2／4／8；不能在 i32 中计算字节数。
5. 上述范围检查中，任意两个非空视图只要至少一方可写，其字节范围就不得重叠。检查跨元素类型，不能只比较同类型指针或首地址。

仅由只读 byte／char 视图组成的既有接口保持 RFC 0041／0043 原检查路径，不追溯增加范围回绕检查。只读视图间允许完全或部分重叠；两个非空范围相邻合法；空视图不占范围。形状或范围非法一律在函数体前 panic 70，即使参数未被使用，或前一个参数的地址无法访问也不先解引用它。

范围与别名检查使用整数地址计算，不给外部指针添加 inbounds／noalias 承诺，不检查内存分配是否存在或是否有权限。宿主负责完整区域已初始化、有效、同步借用期间地址稳定且无冲突并发访问；托管数组必须固定至最后一次同步调用返回，指针本身不是 GC 根。

可写视图直接修改宿主存储；一般失败不自动回滚。数值 out 使用独立内部槽，正常返回后按形参顺序复制，外部输出可同址或覆盖输入／可写视图。输出指针不参与视图重叠限制，宿主仍须保证完整输出类型字节数的可写区域。panic 不展开到宿主栈，不保证完成输出复制。

## 实现与边界

准入复用 NumericTypes.IsNumeric，元素对齐与步长复用 TargetLayout。现有包装器的统一描述符检查、64 位范围计算、跨类型重叠检查、视图构造和顺序复制输出保持同一条生成路径；源码函数继续使用既有借用规则与泛型数值视图实现。不新增拥有分配、中转数组、隐式封送或独立数值运行时。

整数底层枚举视图见[RFC 0323](0323-native-enum-abi.md)。仍不开放 bool、可空、未标注结构或拥有元素的外部视图；显式Sequential结构视图扩展见[RFC 0325](0325-sequential-native-struct-exports.md)，内部 Copy／unmanaged 能力不自动构成外部稳定布局。拥有数组／集合／字符串、视图返回、ref／in／out 视图句柄及未满足显式原生存储契约的引用参数未开放；数值／枚举in/ref的直接借用和与视图统一的范围检查见[RFC 0324](0324-native-reference-exports.md)。此能力不改变 Main、CLR/BCL 兼容、外部函数导入或其他平台的范围。

## 短验证

验证十三种类型的只读与可写包装器、元素对齐、宽范围及未开放形状；一个 Release DLL 覆盖全部类型的原始位复制、完整输出和哨兵、容量失败、相邻／空区域、out 覆盖输入、共享只读区域，以及 float／double 计算和混合参数。少量独立短进程验证代表性的 2／4／8 B 对齐、负长度、null、范围回绕、跨元素重叠与未使用参数检查，执行设 10 秒上限，不引入旧保护页矩阵或长时间测量。

实际批次见[进度](../进度.md)，可运行输入、C 头文件和 .NET 10.0.10 宿主见 [numeric-buffers](../../examples/numeric-buffers/README.md)。Rust 仍是运行性能、内存及生成代码质量主对照；宿主调用和短语义检查只验证功能，不作为整体目标或相对 GC 速度达标的证据。
