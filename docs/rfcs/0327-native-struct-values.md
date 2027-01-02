# RFC 0327：Windows x64结构体按值参数与返回

状态：原型，目标为Windows x64的固定参数C ABI。落实根设计第14.1–14.3节，复用[RFC 0325](0325-sequential-native-struct-exports.md)的显式Sequential布局和[RFC 0326](0326-sequential-native-struct-imports.md)的导入，在两个方向开放结构按值传参及返回。

## 声明和语义

~~~csharp
using System.Runtime.InteropServices;

[StructLayout(LayoutKind.Sequential)]
struct Packet { public double Reading; public long Stamp; }

static class Native
{
    [DllImport("math.dll", EntryPoint="echo")]
    public static extern Packet Echo(Packet value);
}

static class Api
{
    public static unsafe Packet Echo(Packet value) => Native.Echo(value);
}
~~~

按值参数和结果接受已通过原生布局校验的结构，可混合数值／枚举、in/ref/out及按值Span／ReadOnlySpan。保持精确名义类型、调用顺序、默认值与初始化规则，实际导入调用仍须unsafe。结构任意递归字段含char时，DllImport显式CharSet.Unicode，包括仅出现在返回位置的结构；char仍对应Rust u16，枚举对应其底层整数。

按值参数在普通实参求值阶段取得完整值快照。被调用方修改其局部副本不会修改调用者来源；同一来源可取得多个按值快照并另以ref传入。参数和结果是独立值，不成为外部可保留的拥有者或借用句柄。结构字段仍只支持数值、整数底层枚举和显式布局嵌套结构；class、拥有／借用字段、结构数组形参、可空结构、结构引用返回、自动属性／bool、Pack／Size／Explicit和隐藏布局未开放。现有struct释放钩子拒绝规则保持，不引入资源跨界转移／释放协议。

## Windows x64映射

分类使用TargetLayout的完整结构大小，包括自然内部及尾部填充，不使用字段数量或浮点字段类型猜测：

| 总大小 | 按值参数 | 返回 |
| --- | --- | --- |
| 1／2／4／8 B | 同宽i8／i16／i32／i64整数载体；按参数位置使用整数寄存器或栈位置 | 对应宽度RAX位模式 |
| 其他已支持的非零大小 | 指向调用方独立副本的指针，临时基址16 B对齐，占一个参数位置 | 第一参数为隐藏结果地址；其余参数位置后移，返回时RAX为该地址 |

单float或double字段的结构仍使用整数载体，与原生浮点标量的XMM传递不同。3／6 B不向上取整为一个整数寄存器；16 B也不拆成两个整数参数。本目标没有System V聚合分类或vectorcall，也不开放可变参数。

外部函数或调用方须提供符合真实ABI的隐式结构副本和隐藏结果存储。较大参数地址16 B对齐，结果存储满足结构自然对齐并具有足够可写空间；存储在调用期间有效，不能作为跨调用保留地址。隐式ABI指针以遵约调用者为前提，不归入显式引用／视图的描述符拒绝协议，不承诺任意伪造调用可被检查后安全终止。

字段值及完整整数／枚举、浮点位模式保持；填充字节内容不作保证，不能依赖整块memcmp或字节哈希判断值相等。C++绑定应使用匹配的平凡C布局类型，不把C++对象、构造／析构或非平凡返回约定映射到此结构合同。Rust使用匹配固定宽度字段和repr(C)，普通Rust ABI不在合同内。

## 原生降低

导入包含按值结构参数或结构结果时，生成一个internal LLVM包装函数，对内接受原有完整语言值，对外执行Windows x64分类。较大参数在包装函数入口建立独立16 B对齐的栈副本，原值不直接暴露给外部代码；小结构经同宽整数暂存槽重新解释。小载体暂存槽先初始化，避免把未写填充位作为未定义整数传播；此实现不将填充内容升级为外部合同。

较大返回使用LLVM sret属性的隐藏结果指针，再读回完整语言值；小结构从整数结果恢复原类型。包含结构结果但没有参数的工厂同样经过该路径。混合Span仅在包装函数的实际外部调用处展开指针与i32元素数量；普通LIR调用不提前展开两次。没有按值结构的旧标量和引用／视图导入继续使用原有IAT直调路径。

导出包装器接收对应整数载体或隐式副本，转换为内部函数的原结构值，再按相同规则返回。显式in/ref仍直接借用，out沿原独立槽在正常返回后按参数顺序复制；已有全部显式地址先检查的顺序、范围回绕和借用重叠规则保持。按值副本不作为活跃来源借用参与重叠拒绝。

临时结构存储均为栈槽，不新增原生堆分配、CLR封送或GC依赖。入口槽位位于包装函数入口，不在调用者循环中反复动态扩栈。优化器可消除中间装载、存储和包装调用；本RFC不以IR形状替代最终性能证据。

## 解释器

结构桥复用既有字段编码与存储区域。每个按值实参和结构结果建立独立区域，与显式引用／视图的共享地址映射分开；全部临时区域基址调整为16 B对齐，并在本次同步调用中固定。小结构以同宽无符号整数装箱进入calli，较大参数传临时地址；较大结果显式添加第一地址参数，并按Win64返回地址读取RAX。

正常返回后，结构结果按目标布局恢复名义类型；按值临时区域的修改不回写来源，ref/out及可写视图仍按原协议回写。原整数／枚举／浮点位模式保留，固定句柄在finally释放。转换、复制、临时字节数组和固定句柄仅属于.NET解释器宿主，不进入原生产物。

## 验证与示例

定向静态检查覆盖13种数值及8种整数底层枚举的单字段结构，检查导入／导出的整数载体，以及零参数工厂和void消费。另覆盖3／6／12／16／24／32 B的隐式副本及sret、嵌套布局和填充后的总大小、同入口精确参数／结果类型、递归char结果和输入、unsafe及确定赋值。

一个限时Rust联合用例复用[native-struct-values](../../examples/native-struct-values/README.md)的Sharpest模型、Rust库及消费者输入。独立HIR解释器和一个优化Sharpest DLL运行相同检查；Rust消费者按真实C ABI调用Sharpest，随后进入Rust导入库，覆盖各载体、较大结构、混合整数／浮点／Span／引用／输出参数、值快照、NaN载荷及负零。原始ABI探针检查独立副本地址和16 B对齐；显式原始返回声明核对隐藏结果地址确实通过RAX返回。

实际批次、失败修正与范围见[进度](../进度.md)。不另构建示例EXE，不扩大旧原生矩阵或长性能测量。Rust仍是性能、内存及代码质量主对照；这些检查证明局部ABI与语义，不代表完整FFI、全平台、部署闭包或总体性能验收。

## 参考

- [Microsoft：x64 calling convention](https://learn.microsoft.com/en-us/cpp/build/x64-calling-convention)：Parameter passing与Return values。
- [LLVM 20.1：Language Reference](https://releases.llvm.org/20.1.0/docs/LangRef.html)：sret参数属性及其与平台ABI的关系。
