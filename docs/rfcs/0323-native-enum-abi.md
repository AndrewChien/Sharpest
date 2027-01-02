# RFC 0323：开放值域枚举的原生 ABI

状态：原型。落实根设计第14.1–14.3节，将现有整数底层枚举接入导入／导出的数值ABI。接续[RFC 0250](0250-numeric-scalar-exports.md)、[RFC 0251](0251-numeric-buffer-exports.md)、[RFC 0252](0252-numeric-copyout-exports.md)及[RFC 0320–0322](0320-native-scalar-imports.md)，目标仍为Windows x64。

## 表示与语法

~~~csharp
using System.Runtime.InteropServices;
enum WireState : ushort { Ready = 1, Done = 2 }
static class Native
{
    [DllImport("enum_math.dll", EntryPoint = "next_state")]
    public static extern WireState Next(WireState value);
}
~~~

枚举直接采用已声明底层整数的大小、对齐、位模式及固定参数调用约定；默认底层类型为int。不增加标记、装箱、成员表、marshaller、运行时验证或包装对象。

| Sharpest枚举底层 | C边界整数 | Rust边界整数 | 大小／对齐 |
| --- | --- | --- | --- |
| byte | uint8_t | u8 | 1 B／1 B |
| sbyte | int8_t | i8 | 1 B／1 B |
| short | int16_t | i16 | 2 B／2 B |
| ushort | uint16_t | u16 | 2 B／2 B |
| int | int32_t | i32 | 4 B／4 B |
| uint | uint32_t | u32 | 4 B／4 B |
| long | int64_t | i64 | 8 B／8 B |
| ulong | uint64_t | u64 | 8 B／8 B |

C／Rust绑定必须明确选择对应固定宽度整数；不能仅凭外部类型名或枚举成员相同证明表示一致。char、bool、float、double、nint／nuint不成为枚举底层类型。本RFC不开放Flags／成员属性、Enum标准库、字符串格式化或一般聚合ABI。

## 开放值域和名义类型

全部底层位模式有效，包括未命名值、空枚举和重复成员别名；外部返回和写入不检查值是否列于成员中，不以未知成员构造无效值或niche。Rust绑定使用对应整数，不得把此开放值域直接当作只有少数合法判别值的Rust封闭枚举。

只有边界存储采用底层表示，语言内仍保留原枚举类型。同底层的不同枚举、枚举与整数不能隐式互换；显式转换、精确in/ref/out匹配、Span元素类型、默认值与既有重载规则继续生效。同一DLL入口的重复声明仍比较精确枚举身份及模式，不因底层相同而合并不同声明。命名空间／类型别名与枚举可选默认值沿现有绑定。

## 导入和导出

导入支持枚举按值参数、枚举返回、枚举in/ref/out以及按值ReadOnlySpan<E>／Span<E>。借用均只在同步调用期间有效，显式scoped可选，调用继续需要unsafe。out必须由外部函数初始化，in只读，禁止地址逃逸及不一致的ABI声明。ushort底层枚举是整数，不需要char专属的CharSet.Unicode。

导出支持枚举按值参数、枚举返回、out枚举复制输出及按值枚举视图；in/ref同步直接借用扩展见[RFC 0324](0324-native-reference-exports.md)，目标仍是唯一、可访问的static方法。引用返回、in/ref/out视图句柄、可空枚举、拥有数组形参及聚合仍拒绝。out沿原协议使用非空／正确对齐的指针，内部独立输出槽，正常返回后按参数顺序复制完整底层宽度；外部输出与输入的别名规则不变。

枚举视图按原位置展开为数据指针和有符号32位元素数量，底层元素紧密存储。既有形状、对齐、可写字节范围不重叠、来源有效性及外部责任保持；只读可重叠，不按成员声明过滤缓冲区数据。数量以元素计，不能误写为字节数或Rust usize。详见[RFC 0321](0321-native-scalar-borrows.md)和[RFC 0322](0322-native-buffer-imports.md)。

## 实现与短验证

导入和导出共享原生标量准入判断，解释器只在非托管桥接处选择底层CLR整数类型，返回值及ref/out／视图写回仍带原枚举类型。原生LLVM复用既有整数表示；导入没有额外元素复制或包装，导出out仍保留协议要求的复制，不将二者混为一个成本模型。没有视图的标量桥与临时固定缓冲区桥均保留完整整数位模式，宿主桥接成本不进入原生产物。

一个限时Rust联合用例覆盖八种宽度的枚举按值、返回、in/ref/out及视图导入；实际Rust进程再调用Sharpest DLL的枚举按值／返回、out及视图导出，并调用组合程序。包括负值、高位无符号值、64位宽值及未命名值；独立HIR解释器核对同一组合输入和资源平衡。仅构建一个Sharpest DLL，不扩大旧原生矩阵或长性能校准。

静态短检查验证八种宽度的IR、导出输出槽／视图形状、名义类型冲突、别名／默认值和仍受限的形状。可运行输入见[native-enums](../../examples/native-enums/README.md)，实际批次、失败和修正见[进度](../进度.md)。Rust仍为性能、内存及代码质量主对照；这些功能检查不构成完整FFI、部署闭包或总体性能验收。
