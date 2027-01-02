# RFC 0319：跨文件 partial 方法

状态：原型。接续[RFC 0212](0212-partial-types.md)与[RFC 0213](0213-partial-records.md)，为已有partial class、struct及只读位置记录提供定义声明与实现分离，对应根设计第6章的语言兼容契约。

## 定义、实现与调用身份

~~~csharp
// Program.Declarations.sp
static partial class Program
{
    private static partial T Echo<T>(T value) where T : unmanaged;
    private static partial int Read(int value = 7);
    static partial void Trace(int value);
    static int Main() { Trace(Read()); return Echo(Read()); }
}

// Program.Implementation.sp
static partial class Program
{
    private static partial U Echo<U>(U input) where U : unmanaged => input;
    private static partial int Read(int input) => input;
}
~~~

定义声明以分号结束，实现有块体或表达式体。两部分均须写partial，且各自所在的类型声明也须写partial；可以位于同一文件、同一类型部分或同次编译的不同文件。单独的实现、重复定义或多个匹配实现均拒绝。

按方法名、泛型数量及原有参数签名选择唯一配对，返回类型不能区分重载。配对后检查实际返回类型、按值／ref／ref readonly返回、参数类型与in/ref/out方式、params、scoped、扩展接收者this、static、readonly、显式unsafe和访问修饰符。元组项名含嵌套位置须一致；泛型约束及其接口集合按位置重命名后等价。签名不一致、缺失必需实现和不支持的partial位置报告SHP3071，普通参数／泛型／属性错误沿用既有诊断。

非void返回、引用返回或含out参数的方法必须显式写出已支持的public、internal或private，并提供实现。显式访问修饰符在定义与实现两边均须出现且一致；即使private void也不能缺实现。参数名和方法泛型参数名可以不同，它们不创建两个重载；普通静态／实例调用、泛型具体化、扩展方法、已有静态接口实现和有实现方法的无捕获委托均使用同一方法身份。

## 原始词法环境与参数

保留两部分原始语法节点，不合成失去源位置的语法树。签名各自在本文件的普通导入、别名和类型上下文中解析后比较实际类型。调用方的具名参数和默认值只来自定义声明；实现中的默认值不改变调用契约，但仍检查它自身的类型、修饰符及可选参数顺序。

函数体只使用实现部分的参数名、泛型参数名、导入、别名和unsafe词法范围。方法泛型参数按位置映射到同一具体类型，重命名后恢复外层类型参数的可见性，不能让定义部分的名字泄漏到实现体。显式unsafe修饰符须在方法两部分一致，类型部分上的unsafe仍只覆盖该部分。

支持的ReadOnlyReceiver和MethodImpl(NoInlining)属性可以来自任一部分，合并到同一符号；同一属性不得在两部分重复。其他属性、修饰符、借用来源、只读接收者和初始化限制继续执行已有规则，不能用实现部分绕过检查。

## 无实现钩子的省略

没有显式访问修饰符、按值返回void且无out参数的partial定义可以不提供实现。此时方法保持可绑定的声明，但不生成函数体或调用；直接调用及条件访问调用的整个接收者、实参和可选默认值求值均被省略。省略发生在借用／移动的LIR降低前，因此不消费拥有实参、不产生运行时借用或参数副作用。解释器遵守同一规则。

名称解析、重载／泛型选择、参数数量与类型、访问权限等静态绑定仍须有效，未知名称和错误类型不能因为调用省略而通过。没有实现的钩子不能形成显式或自然类型委托，也不能作为入口Main。无实现符号不进入借用返回调用图，避免分析未执行的实参或不存在的函数体。

## 表示、验证与边界

编译器在完整类型上配对原始方法声明，每个类型定义只准备一次。只收集定义为可调用FunctionSymbol，绑定体时切换到实现节点；泛型实例传递省略标记。有实现的方法沿原HIR、LIR、LLVM及所有权检查，不增加转发包装、对象头、接口分派或运行时依赖。

共同语法使用固定Roslyn的多文件执行结果作语义参考，并交换输入顺序；短检查覆盖配对、重载、泛型改名／约束、词法上下文、默认值、扩展、记录、引用参数／返回、委托、钩子省略及拥有值转交。唯一限时优化原生用例联合核对拥有值释放与省略调用。实际计数、失败修正与命令见[进度](../进度.md)，可运行输入见[partial-methods](../../examples/partial-methods/README.md)。

接口类型内部的partial方法仍不开放；测试将固定C#参考已接受的形态单独列为Sharpest迁移限制，不标记为C#非法。现有接口由class／struct中的有实现partial方法满足不受此限制。partial属性／索引器／事件、未支持的嵌套类型、虚方法及其他现有语言边界继续独立推进。本功能不构成Rust性能、内存或相对GC速度的验收。
