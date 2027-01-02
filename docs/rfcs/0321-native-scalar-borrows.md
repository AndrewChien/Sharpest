# RFC 0321：原生标量in/ref/out借用

状态：原型。落实根设计第14.1／14.2节的同步外部借用，扩展[RFC 0320](0320-native-scalar-imports.md)的数值DLL导入。目标仍为Windows x64，不引入CLR marshaller。

## 声明和调用

~~~csharp
using System.Runtime.InteropServices;
static class Native
{
    [DllImport("reference_math.dll", EntryPoint = "accumulate")]
    public static extern void Accumulate(scoped in int input, scoped ref int total, out int previous);
}
static class Program
{
    static unsafe int Main()
    {
        int input = 7;
        int total = 10;
        Native.Accumulate(in input, ref total, out int previous);
        return total - previous;
    }
}
~~~

支持原有13种数值类型的in/ref/out参数，可与按值参数混用；char仍须显式CharSet.Unicode。返回继续限按值数值或void，按值数值视图导入见[RFC 0322](0322-native-buffer-imports.md)；整数底层枚举的引用参数见[RFC 0323](0323-native-enum-abi.md)；显式Sequential结构引用导入另见[RFC 0326](0326-sequential-native-struct-imports.md)；不接受引用返回、bool、字符串、未满足显式原生布局的聚合、拥有数组形参、指针类型、回调、参数属性、params或varargs。

scoped可显式写在引用修饰符之前，合法性沿现有参数检查；原生引用参数无论是否写scoped，内部都按调用期间不逃逸的借用契约处理。scoped不改变ABI，也不能证明外部机器码的行为。in支持省略实参in、临时值、隐式数值转换及已有可选默认值；显式in/ref/out要求现有可借用位置及精确类型。ref/out不可声明默认值。非法声明、参数模式冲突及引用权限沿已有诊断，不把语法错误伪称为特定语义拒绝。

使用现有重载、访问检查、具名参数与求值顺序。按值与引用模式可参与已有重载规则；ref/out/in之间仍遵守已有同签名限制。同一原生入口的重复声明必须使用相同DLL、返回类型、参数类型和精确模式；不能把同一符号一处声明为按值、另一处声明为指针，也不能丢失读写／初始化契约。显式scoped与可选值不改变该入口身份。

## 外部借用与初始化契约

每个调用继续需要unsafe。声明作者保证真实函数使用匹配的C ABI，每个引用地址只覆盖一个正确对齐的数值标量；它不是数组起点或聚合布局承诺。同步调用期间不得保存、返回、以整数泄漏、释放或交给异步工作使用该地址，也不能依赖独立标量的相邻布局。需要保留地址的API必须等待独立所有权／句柄设计。

- in只读；被调用方不能通过它修改存储，调用方必须提供已初始化值。
- ref允许读取／写入已初始化的单个标量，调用正常返回后更新原位置。
- out进入时无已初始化值保证，外部函数不得先读旧值，须在正常返回前完整写入该标量。

不生成空指针语义，不接受把空值当引用。未初始化读取、可写参数重叠、活跃只读借用与写借用冲突及只读视图写入继续由现有检查拒绝；多个只读借用可以指向同一位置。外部函数不能绕过这些约束，也不得让panic／异常跨越未约定的展开边界。错误外部实现的内存破坏及缺失out初始化无法仅凭入口声明验证。

## 原生和解释执行

原生EXE／DLL沿已有LIR借用降低，直接把标量位置地址作为Windows x64的ptr参数传给IAT目标。in临时值使用已有临时存储；ref/out写入调用者原存储，没有托管marshaller、自动编码、堆分配或额外的复制输出包装。现有分析在ref/out调用后失效相关数值范围，out正常返回后视为已初始化；不向未检查外部调用添加readonly/noalias等函数属性。

解释器没有可直接暴露的目标内存布局。每次调用为标量建立类型精确的盒子，用IL的pinned引用局部保持地址固定，通过calli传递引用；正常返回后按精确整数／浮点位模式写回ref/out。in不写回。桥及盒子属于.NET宿主，其成本和存储方式不进入生成的原生程序，不将解释器称为原生零拷贝。

同一调用中，解释器按底层存储身份及字段／元素路径共享盒子，使相同只读位置经不同局部别名或重叠只读视图取得同一地址，不同位置保留不同地址。该同步桥不承诺不同调用之间的地址稳定性，借用地址不得逃逸。加载、异常清理、平台、部署与外部阻塞限制沿RFC0320；桥的固定期到本次调用结束，Run结束仍释放已加载DLL引用。

## 验证范围

使用一个限时Rust C ABI DLL，联合检查13种数值的in读取、ref修改、out写入，覆盖NaN载荷、负零、宽整数、char，以及字段／数组／Span位置、具名求值顺序、默认in、丢弃和内联out。相同输入经独立HIR解释器、优化原生EXE及Sharpest DLL导出执行；只读局部别名／重叠视图核对一次调用内指针身份。短负例检查初始化、独占、只读权限、精确类型、参数修饰和入口冲突。

可运行输入见[native-references](../../examples/native-references/README.md)，实际批次、失败与修正见[进度](../进度.md)。不扩展旧原生矩阵，不进行长性能校准。Rust仍是性能、内存及代码质量主对照；这些功能检查不构成完整FFI、部署闭包或总体性能验收。
