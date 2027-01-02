# RFC 0322：原生数值缓冲区导入

状态：原型。落实根设计第14.1／14.2节的批量C／Rust互操作，扩展[RFC 0320](0320-native-scalar-imports.md)及[RFC 0321](0321-native-scalar-borrows.md)。与已有[RFC 0251](0251-numeric-buffer-exports.md)数值视图导出使用相同的指针／数量顺序，目标为Windows x64。

## 声明和ABI

~~~csharp
using System;
using System.Runtime.InteropServices;
static class Native
{
    [DllImport("buffer_math.dll", EntryPoint = "copy_add")]
    public static extern long CopyAdd(scoped ReadOnlySpan<int> source, scoped Span<int> destination, int delta);
}
~~~

ReadOnlySpan<T>／Span<T>按值参数支持byte／sbyte／short／ushort／char／int／uint／long／ulong／nint／nuint／float／double元素，char仍须显式CharSet.Unicode。整数底层枚举元素扩展见[RFC 0323](0323-native-enum-abi.md)。每个视图在其形参位置展开为两个连续C ABI参数：数据指针、32位有符号元素数量。多个视图、普通数值及数值in/ref/out按声明顺序组合，具名实参仍先按源码顺序求值。

上例的C ABI为(source指针, int32长度, destination指针, int32长度, int32 delta)，返回int64。数量按元素计，不是字节数，不是Rust usize；Rust可用*const T／*mut T配i32定义extern "C"函数。没有传递CLR Span对象或把Rust slice内部布局当ABI。相同C#声明的外观不构成CLR P/Invoke封送兼容承诺。

已有数组到视图转换、切片和栈缓冲区可作为输入，拥有数组本身不成为外部形参类型。视图内部均按同步不逃逸契约处理，显式scoped可选。视图参数没有默认值，显式Sequential结构元素扩展见[RFC 0326](0326-sequential-native-struct-imports.md)；不接受in/ref/out视图句柄、视图返回、未满足原生存储契约的元素、字符串、未满足显式原生布局的聚合、自动编码、未开放的参数属性、回调、params或varargs。入口重复声明继续核对精确类型、元素与只读／可写权限。

按[RFC 0329](0329-native-pointer-buffers.md)，Span参数可显式使用[MarshalAs(UnmanagedType.LPArray)]，仅传地址；未标注视图仍按本RFC传递指针和数量。外部计数、终止符及实际访问范围由unsafe声明／调用者保证，不引入CLR封送。

## 借用和外部责任

每个调用需要unsafe。ReadOnlySpan仅允许读取，Span允许读取／修改既有已初始化存储；它不是out缓冲区。现有借用检查负责拒绝可写重叠、活跃只读来源写入、只读视图转可写和调用期间失效，多条只读视图可以重叠，单个标量in可以指向同一只读缓冲区元素。数组AsSpan产生可写视图；需要重叠读取时先取得ReadOnlySpan，再从只读来源切片，不用隐式转换放宽独占规则。

原生调用保留现有切片偏移、元素对齐和元素数量。默认空视图使用空指针及0数量；非空存储的零长度切片可以携带对齐的非空或末尾地址。外部函数先处理0数量，不得据此解引用或要求每个空视图指针都相同。非空范围由有效Sharpest视图提供；外部代码只可访问范围内元素，不得保存、返回、以整数泄漏、释放或异步使用地址，不能修改只读数据，不得让异常／panic跨越未约定边界。

指针身份可在同一调用中按实际重叠关系比较。不同元素类型不开放重解释视图；跨调用地址稳定及可保留外部缓冲区仍需独立所有权／句柄设计。scoped只说明语言侧契约，不能证明DLL遵守它。外部写入不是事务，原生进程失败不承诺回滚；错误的外部实现不属于安全执行保证。

## 编译与解释执行

原生EXE／DLL从视图描述符提取数据指针和i32数量，直接传给IAT目标；传递视图不产生额外堆分配、元素复制、托管marshaller、自动编码或Sharpest包装函数。借用降低及权限沿已有LIR路径，不改变普通Sharpest函数的视图ABI或已有导出包装，也不向外部函数添加readonly/noalias等未经证明属性。导入库生成和部署沿RFC0320，构建时不要求真实DLL存在。

解释器为每次调用涉及的底层存储创建类型精确的临时数值数组，复制实际传入范围；数组在非托管调用期间由GCHandle固定，finally释放固定句柄。多条重叠视图共享同一数组并叠加各自偏移；与视图同源的数值in/ref/out也使用相同元素地址，其他标量引用使用独立固定数值槽。非托管calli桥按展开后的真实参数顺序调用，正常返回后回写可写视图范围和数值ref/out，保留完整整数／浮点位模式。

解释器的临时数组、复制和固定成本属于.NET宿主，不进入原生程序，也不以解释器宣称零拷贝。只读范围不回写，固定只覆盖本次同步调用，不承诺跨调用地址稳定。没有视图的标量导入沿原有桥接路径；平台、加载失败、DLL句柄释放及外部阻塞边界沿RFC0320。

## 短验证范围

使用一个限时Rust C ABI DLL检查13种元素的批量复制、切片偏移、邻近元素保护、完整宽整数、char、NaN载荷及负零；组合浮点／整数／多视图／out参数核对Windows x64寄存器与栈传递。另检查重叠只读视图和同源标量in的地址身份、默认空视图和末尾空切片、栈缓冲区、具名参数求值顺序及后续再借用。

同一输入经独立HIR解释器、优化原生EXE和Sharpest DLL导出执行，另做声明及权限短负例。没有扩大旧原生矩阵或长性能校准。可运行输入见[native-buffers](../../examples/native-buffers/README.md)，实际批次、失败和修正见[进度](../进度.md)。Rust仍为性能、内存及代码质量主对照；这些功能检查不构成完整FFI、部署闭包或总体性能验收。
