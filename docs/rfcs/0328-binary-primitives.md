# RFC 0328：BinaryPrimitives标量字节序操作

状态：原型，目标为当前Windows x64。落实根设计第4.4、8.3和14节的数值、连续存储及二进制互操作需求，提供System.Buffers.Binary.BinaryPrimitives的受支持标量门面，沿用C#声明与调用语法。

## API范围

~~~csharp
using System.Buffers.Binary;

Span<byte> packet=stackalloc byte[16];
BinaryPrimitives.WriteUInt32BigEndian(packet.Slice(1),0x89abcdefu);
uint value=BinaryPrimitives.ReadUInt32BigEndian(packet.Slice(1));
bool success=BinaryPrimitives.TryReadInt64LittleEndian(packet,out long stamp);
~~~

| 类型 | 方法名称中的类型片段 | 字节数 |
| --- | --- | --- |
| short／ushort | Int16／UInt16 | 2 |
| int／uint | Int32／UInt32 | 4 |
| long／ulong | Int64／UInt64 | 8 |
| nint／nuint | IntPtr／UIntPtr | 当前目标为8 |
| float／double | Single／Double | 4／8 |

以上每种类型支持LittleEndian与BigEndian两个方向，每个方向有四种方法：

- T ReadXxxEndian(ReadOnlySpan<byte> source)。
- void WriteXxxEndian(Span<byte> destination,T value)。
- bool TryReadXxxEndian(ReadOnlySpan<byte> source,out T value)。
- bool TryWriteXxxEndian(Span<byte> destination,T value)。

另外提供byte、sbyte和上述八种整数类型的ReverseEndianness(value)标量重载。单字节反转为恒等。共90个公开方法，参数名与模式沿.NET 10相应API，可按已有规则使用具名实参、方法组、别名、普通／全局命名空间和静态导入。

不提供ReadByte／ReadSByte、char或bool专用方法，不新增Half、Int128／UInt128。批量Span反转、任意结构重解释、MemoryMarshal、原始指针和自动序列化不在此RFC内。nint／nuint沿当前目标宽度，不承诺32位或其他尚未开放平台。

## 位模式与范围

长度以字节计。方法只读写开头对应宽度的字节；输入／输出可以更长，尾部及切片外的内容保持。切片偏移无需满足标量对齐，按字节位置处理，不把任意偏移冒充已对齐的标量指针。大小端由方法名称决定，与数据来源或宿主当前字节顺序无关。

整数按完整宽度编码和解码，有符号值使用相同位模式；反转不执行数值饱和或算术转换。float／double使用原始IEEE位模式，包括负零、无穷、NaN符号／载荷与quiet／signaling位，不通过数值转换恢复。

普通Read／Write先以Slice验证完整所需范围，长度不足走现有边界失败：独立HIR解释器抛SharpestPanicException，原生产物以panic 70终止。不会以短输入补零或对短输出写入前缀，不提供.NET可捕获异常。完整目标范围检查在第一次字节写入之前。

TryRead在长度不足时返回false并将out赋为该类型合法默认值，包括浮点正零；不读取缺失字节。TryWrite在长度不足时返回false且不改变目标。零长度视图合法进入Try方法并失败。调用实参仍按源码顺序求值一次，具名实参之后按形参位置传递；失败不回滚实参求值产生的其他副作用。

## 借用与实现

读取共享借用ReadOnlySpan<byte>，写入独占借用Span<byte>，复用既有数组转换、切片、栈存储、来源与权限分析。不消费数组、不返回视图，不增加可逃逸地址；活跃只读来源不能同时交给写入操作。输入元素必须是byte，不把Span<int>或其他元素存储隐式重解释为字节。

实现主体为可信内嵌BinaryPrimitives.sp中的普通Sharpest函数，复用Span切片、字节索引、整数移位／按位操作及正常函数调用，不增设第二套借用IR。符号和算术转换明确使用无溢出的载体或unchecked截断，不受调用者checked上下文改变位模式。

浮点到整数及反向仅需四个私有位转换体，复用现有同宽BitCast通路。内嵌语法节点身份决定其可信性；源码路径、方法名和同名类型不能取得编译器内置体。源程序声明System.BitConverter不会改变这些内部转换，也不为此强制加载公开BitConverter门面。

仅在输入出现BinaryPrimitives名称且没有同全名源码类型／命名空间遮蔽时添加门面。System.Buffers与System.Buffers.Binary是已知命名空间，未使用的合法using不强制添加函数。没有反射、CLR元数据绑定、GC、临时拥有数组或每次调用的堆分配。原生最终指令选择和性能仍须独立验证，不因源函数由移位组成就宣称已经达到Rust吞吐。

## 验证与示例

测试检查全部公开API的参数／结果类型、模式和参数名与本机.NET 10相应签名一致；此项只作迁移契约补充。定向语义输入验证各整数及浮点位模式、大小端字节、窗口哨兵、较长与较短视图、Try失败、标量反转和零堆分配；另覆盖别名、静态／全局导入、方法组、具名求值顺序、源码遮蔽、伪造运行时路径、权限与未开放形状。

一个限时Rust消费者复用[binary-primitives](../../examples/binary-primitives/README.md)的模型和消费者源码，通过一个优化Sharpest DLL验证动态输入的from_le_bytes／from_be_bytes、to_le_bytes／to_be_bytes及swap_bytes结果，包括高位整数、NaN、负零、未对齐切片、输出哨兵、空及短Try范围。正常用例之后以同一消费者的两个短进程验证普通短读／短写进入panic 70。没有额外旧原生矩阵、长性能采样或全仓回归。

实际批次、失败修正、验证夹具调整及耗时见[进度](../进度.md)。Rust仍是性能、内存及代码质量主对照；.NET签名核对不替代Rust基准，局部语义和资源检查不代表总体性能、完整BCL或全平台验收。

## 参考

- [.NET 10 BinaryPrimitives源码：小端读取](https://github.com/dotnet/runtime/blob/v10.0.0/src/libraries/System.Private.CoreLib/src/System/Buffers/Binary/BinaryPrimitives.ReadLittleEndian.cs)。
- [.NET 10 BinaryPrimitives API](https://learn.microsoft.com/en-us/dotnet/api/system.buffers.binary.binaryprimitives?view=net-10.0)。
