# RFC 0056：方法的 NoInlining 控制

状态：原型。只开放本节列出的 C# 属性形式，不实现通用自定义属性或反射。

普通 static、class/struct 实例方法支持现有 C# 写法：

```csharp
using System.Runtime.CompilerServices;

static class Parser {
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int ParseSlow(int value) => value + 1;
}
```

属性名可带 Attribute 后缀，可通过当前编译单元或命名空间的 `using System.Runtime.CompilerServices;` 引入，也可使用完整名称或 `global::` 完整名称。参数必须为同一 BCL 名称下的 `MethodImplOptions.NoInlining` 成员访问；完整名称可以绕过短名称的源码遮蔽。若源码类型或枚举遮蔽短名称，不赋予其编译器内建含义。此约定不提供任意 .NET 类型绑定或属性构造执行。

每个方法最多一次该属性，只接受一个无命名参数，不接受 attribute target、数值常量、位组合、别名、其他 MethodImplOptions、构造函数或 getter/accessor 标注。无参数、重复或不识别的属性在声明收集阶段报告 SHP0002，即使该方法未被调用也检查。现有 ReadOnlyReceiver 可以与其并列，两者分别约束接收者效果和优化策略。属性不改变私有访问、参数求值顺序、拥有值移动、借用来源、正常清理或 panic 契约。

NoInlining 作为 FunctionSymbol 元数据贯穿 HIR/LIR，在该方法的 LLVM 定义上输出 `noinline`，不用于 C ABI 包装器。无此属性的方法使用原来的成本模型。dev/release 均保留该控制，后续额外 LLVM 管线不得移除已有 noinline。它禁止函数体内联，不阻止独立证明成立的常量传播、未使用函数删除或无效果调用消除；因此不承诺运行时一定存在某个调用、固定栈帧或可观察的调用边界。没有新增运行时属性对象或 CLR 依赖。

本功能用于显式保留大函数边界，也允许小包装器按成本模型内联。是否减少耗时、编译成本或代码体积必须分别测量，不能由属性名推导。CSV EOF 实验将普通读取逻辑放入 private NoInlining 方法，在公开 MoveNext 中检查已经到达 EOF 的情况；读取器所有状态、错误输出清理、跳过表头与 Reset 的语义仍按 RFC 0052 验证。

验证包含真实 C#、HIR、native O0/O2 值与副作用，标准名称/遮蔽/非法声明，递归、in/ref 返回和拥有值转交，实际代码生成前 IR 中的属性组及仍有副作用的调用。资源门禁和既有未标注程序全部保留。完整内联提示集、AggressiveInlining/NoOptimization、跨包属性编码和通用 BCL 属性兼容继续另行设计。
