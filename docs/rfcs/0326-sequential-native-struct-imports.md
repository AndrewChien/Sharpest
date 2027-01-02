# RFC 0326：显式顺序布局结构的原生引用与缓冲区导入

状态：原型，目标为Windows x64。落实根设计第14.1–14.2节，在[RFC 0325](0325-sequential-native-struct-exports.md)明确布局的基础上补齐DllImport方向，接续[RFC 0321](0321-native-scalar-borrows.md)和[RFC 0322](0322-native-buffer-imports.md)的同步借用。原生结构按值传参／返回的独立ABI降低见[RFC 0327](0327-native-struct-values.md)。

## 声明和调用

~~~csharp
using System.Runtime.InteropServices;

[StructLayout(LayoutKind.Sequential)]
struct Sample
{
    public byte Tag;
    public double Reading;
    public long Stamp;
}

static class Native
{
    [DllImport("samples.dll", EntryPoint = "exchange")]
    public static extern void Exchange(in Sample input, ref Sample target, out Sample previous);
}
~~~

支持已通过布局校验的结构in/ref/out，以及按值ReadOnlySpan<S>／Span<S>；可混合既有按值数值／枚举、标量引用和视图，返回仍限数值／枚举标量或void。每个引用对应一个单结构地址，每个视图仍按形参位置展开为数据指针及有符号32位元素数量。scoped、具名参数、可选in默认值、初始化和已有调用顺序规则保持。每次实际调用仍须unsafe；同DLL同入口仍核对精确名义类型、参数模式和视图读写权限，相同布局不能合并不同源码结构类型。

字段与布局完全沿RFC0325：非泛型普通struct、唯一无目标Sequential标注、至少一个显式实例字段、递归数值／枚举／已标注结构、源码顺序自然对齐与尾部填充。readonly字段／结构可作为输入，字段可见性不改变外部存储合同。Copy／unmanaged不能替代布局标注；不开放Pack、Size、Explicit、自动属性或其他隐藏布局。

结构按值参数与返回另见RFC0327；引用返回、可空结构引用、拥有结构数组形参、in/ref/out视图句柄、未受支持的元素／拥有类型、回调、自动编码和参数属性仍拒绝。可跨界的结构不是CLR对象，也不需要为每个类型生成托管marshaller。

## char与完整位模式

只要结构的任意递归字段为char，该DllImport就必须显式CharSet.Unicode，包括out和结构视图。char传递一个UTF-16码元，不转码、不验证代理项；Rust字段须用u16，不能直接使用Rust char。ushort及ushort底层枚举不是char，不因此要求Unicode。StructLayout自身的CharSet选项仍不开放。

整数／枚举保留底层完整位宽，浮点字段按自身位模式传输，含NaN载荷及符号零；枚举保留未命名值，Rust使用对应底层整数。字段偏移、结构总大小及对齐属于ABI合同，填充字节内容不作保证。不能依靠整块memcmp或原始字节序列化证明值相等。

## 同步借用与外部责任

原生EXE／DLL复用现有引用／视图降低，直接把实际存储地址传给IAT目标，保留结构字段偏移、数组步长与切片偏移；没有额外结构复制、拥有分配或托管封送。in临时值仍使用已有临时存储。in只读、ref可读写且进入时须完整初始化；out进入时无旧值初始化保证，外部函数须在正常返回前初始化全部实际字段。

全部地址仅在本次同步调用中有效。外部函数不得保存、返回、以整数泄漏、释放或异步使用它们，不得通过in／ReadOnlySpan修改存储，不能越过范围或引入冲突重入／并发访问。结构视图数量以元素计，先处理零数量；末尾空切片可能携带非空地址，不得解引用。调用继续遵守既有只读共享、可写独占及确定赋值检查；外部实现的内存错误或缺失out初始化不能仅凭声明验证。

导入直接使用调用者存储，out也直接写入；这与导出包装器的out独立槽／返回后复制协议不同。参数求值／外部写入不是原子事务，不保证失败回滚。不得让Rust panic、C++异常或其他未约定展开跨越边界。声明、加载时机、平台、部署及链接工具契约沿[RFC 0320](0320-native-scalar-imports.md)。

## 解释器桥接

独立HIR解释器没有可直接暴露给外部代码的目标结构存储。包含结构引用或结构视图的调用使用临时字节缓冲区，按TargetLayout递归写入／读取实际字段，以小端数值位模式传输，基址显式调整至16 B对齐并在调用期间固定；释放路径置于finally。外部调用前仅复制实际传入的输入字段／视图范围，out不读旧值；正常返回后回写ref/out与可写视图，恢复原来的结构、枚举及字段类型。

同次调用按实际存储身份及字段路径建立区域。视图为同源序列建立共享区域，叠加元素及嵌套字段偏移；引用先安排最外层的实际结构实参，再映射其嵌套结构及标量字段。因此重叠只读视图、结构／字段引用和局部引用别名保持地址关系，不依赖形参排列顺序。没有结构参数的既有标量／数值视图调用保留原桥接路径。

临时转换、字节缓冲区和固定句柄均属于.NET编译器宿主，不进入生成的原生程序；不将解释器称为原生零拷贝，不保证跨调用地址稳定性。桥接不会证明外部实现遵守借用或填充规则，也不通过复制修复非法外部写入。

## 短验证与示例

定向静态检查覆盖13种数值及8种整数底层枚举字段的结构引用／视图IR、名义类型、嵌套char的Unicode要求、in默认值、权限与初始化、重复入口冲突，以及仍拒绝的形状。

一个限时Rust联合用例复用[native-struct-imports](../../examples/native-struct-imports/README.md)的Model.sp及math.rs，并附加全部字段宽度输入。独立HIR解释器与一个优化Sharpest DLL验证相同组合程序；实际Rust进程调用Sharpest导出的run，再进入Rust库，覆盖Rust→Sharpest→Rust。检查完整位模式、嵌套局部及视图的字段地址、对象字段、栈存储、切片／哨兵、空视图、容量失败、混合数值寄存器／栈参数及out初始化／丢弃。不构建独立Sharpest EXE，不扩大旧原生矩阵或长性能测量。

实际批次、失败修正与范围见[进度](../进度.md)。Rust仍是性能、内存及代码质量主对照；局部布局与调用正确性不构成完整FFI、全平台、部署闭包或总体性能验收。
