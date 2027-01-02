# RFC 0320：Windows x64标量原生导入

状态：原型。落实根设计第14.1／14.2节的首批入站调用能力，接续[RFC 0250](0250-numeric-scalar-exports.md)的数值C ABI，使Sharpest能调用C／Rust导出的原生DLL。数值引用参数扩展见[RFC 0321](0321-native-scalar-borrows.md)，数值视图导入见[RFC 0322](0322-native-buffer-imports.md)。

## 声明和绑定

~~~csharp
using System.Runtime.InteropServices;
static class Native
{
    [DllImport("math.dll", EntryPoint = "add", CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern int Add(int left, int right = 4);
}
static class Program
{
    static unsafe int Main() => Native.Add(3);
}
~~~

导入是非泛型类型中的static extern方法，只有DllImport或DllImportAttribute一个属性，不允许函数体、方法泛型、接口声明、引用返回或其他修饰符。class／struct和已有partial类型中的普通静态容器沿现有规则处理；导入不成为Main入口，也不能直接作为原生导出目标，需提供普通包装函数。

属性身份识别支持完整名、普通／全局命名空间导入及命名空间别名。源码同名类型的遮蔽继续生效，不因属性或方法拼写取得外部调用能力。导入方法参与原有访问、重载、具名实参、可选参数和泛型包装调用；参数按源码顺序先求值，随后按形参位置传递，默认值在编译期填入。

第一个属性实参为DLL文件名字符串字面量：不带路径、ASCII字母／数字／下划线／连字符／点，后缀.dll。EntryPoint可指定ASCII标识符，省略时使用方法名。当前没有序号导入或隐式A／W后缀查找，使用精确导出名。

支持的可选命名属性为EntryPoint、ExactSpelling=true、PreserveSig=true、SetLastError=false、CallingConvention.Winapi／Cdecl／StdCall，以及CharSet.Unicode。重复、未知选项及其他值均报告SHP3072，不静默忽略。三个受支持调用约定在本目标使用同一Windows x64固定参数ABI，不承诺其他平台或x86行为。

## 数值与外部契约

参数支持按值byte／sbyte／short／ushort／char／int／uint／long／ulong／nint／nuint／float／double，返回相同数值类型或void；这些数值的同步in/ref/out借用见RFC0321。按值数值Span／ReadOnlySpan的指针／数量ABI见RFC0322；整数底层枚举扩展见[RFC 0323](0323-native-enum-abi.md)；显式Sequential结构的引用／视图导入见[RFC 0326](0326-sequential-native-struct-imports.md)；结构按值／返回另见[RFC 0327](0327-native-struct-values.md)；不接受bool、字符串、拥有数组形参、未满足显式原生布局的聚合、委托、params、__arglist或未开放的参数属性；这些类型不能自动进入CLR封送或隐式复制路径。char须显式CharSet.Unicode，传递原始16位码元而不转码；nint／nuint为本目标64位有符号／无符号整数。

每个实际导入调用需要unsafe词法范围。声明作者和调用者保证真实DLL的函数签名、调用约定、外部状态及线程要求与声明一致；错误ABI可破坏进程，编译器只检查源码契约，不能从一个入口名证明外部实现。不得让Rust panic、C++异常或其他未约定展开穿过边界。nint／nuint可作为显式整数句柄，不因此获得safe指针解引用或托管对象固定能力。

本阶段只支持直接调用。导入方法不能直接形成显式或自然委托；可自行编写显式unsafe普通包装方法，再按现有规则取得该包装方法的委托。回调、可保留外部借用、结构布局和失败／释放协议仍须独立设计。

同一进程链接符号名在本阶段只对应一个DLL及完全相同的签名；同DLL可有多个名称不同、参数名／默认值不同的相同声明，合并同一IAT符号。跨DLL同入口或签名不一致拒绝。Sharpest现有系统运行库使用的入口不能改绑到其他DLL，以免链接器把运行时调用绑定到错误来源。

仅传地址的Span参数按[RFC 0329](0329-native-pointer-buffers.md)显式使用[MarshalAs(UnmanagedType.LPArray)]，保留已有同步借用和unsafe规则；未标注Span仍传指针和数量。

## 代码生成、链接和部署

已绑定调用保留NativeImport元数据，不伪造空函数体。LLVM模块为实际LIR调用声明外部IAT指针，求完实参后加载并调用；这些标量调用没有托管marshaller、自动编码、隐式结果分配或额外的Sharpest包装函数；结构按值／返回的internal ABI转换包装另见RFC0327。外部调用不添加纯函数／只读内存等未经证明的优化属性。数值位宽与寄存器／栈传递由目标LLVM后端处理。

EXE及DLL构建从实际LIR调用按DLL分组生成.importN.def，再使用链接器同目录的MSVC lib.exe生成导入库并参与既有链接。无需第三方DLL在构建时存在，也不加载该DLL来做check、LLVM生成或链接；库是否存在、导出是否正确属于运行时契约。导入库生成限时20秒，计入可选native.imports计时阶段；过程文件沿输出目录保存并忽略入库。

DLL文件名和入口写入生成IR注释与IAT声明，参与现有对象缓存的IR身份；不绕过前端或安全检查。没有导入调用的构建不要求lib.exe，也不增加自有DLL依赖。原生程序由Windows PE加载器解析导入，自有DLL及其完整依赖由使用者部署到正常系统DLL搜索位置；当前不构建Rust库、不执行Cargo、不下载依赖或自动复制DLL，不把导入库生成等同于依赖闭包验收。

## 解释器与验证边界

解释器在首次调用时加载真实DLL，优先使用声明源码目录中同名文件，找不到时交给宿主系统加载器；按真实入口创建类型精确的非托管calli桥，保留整数符号／位模式、浮点位和void。桥和加载句柄仅属于.NET编译器宿主，不进入生成的原生程序。正常或异常结束Run后清空桥并释放本次加载引用，不能把本机DLL锁定隐藏在永久缓存中。

解释执行当前限Windows x64。它的延迟加载与原生产物PE启动加载时点不同，会真实执行DLL初始化代码；不虚拟化线程局部last-error或其他加载器可观察状态，也不保证中止恶意／永久阻塞的外部函数。SetLastError捕获／恢复、异常展开和外部资源生命周期封装不在本RFC内。加载失败沿现有CLI SHP9001／退出2报告，不能伪造返回值。check不执行DLL。

短验证覆盖所有数值签名及声明拒绝、名称身份、重载／默认值／泛型包装和unsafe边界。联合程序用实际rustc生成C ABI DLL，对照解释器、独立C# P/Invoke子进程、优化原生EXE和导入DLL的可调用导出，检查混合寄存器／栈参数、具名顺序、void副作用、完整宽整数、char、NaN载荷及负零。真实过程及失败／补跑见[进度](../进度.md)，可运行输入见[native-imports](../../examples/native-imports/README.md)。Rust仍为性能、内存及代码质量主对照；C#在此仅补充ABI语义验证，不以一次互操作正确性检查代替性能、部署或完整FFI验收。
