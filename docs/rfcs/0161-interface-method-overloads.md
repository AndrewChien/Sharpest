# RFC 0161：接口方法重载与签名静态分派

状态：原型。在 [RFC 0070](0070-static-interface-constraints.md) 的接口约束中接入 [RFC 0158](0158-ordinary-method-overloads.md) 的方法选择，保持具体化后的直接调用。

## 声明范围

```csharp
interface ISelect
{
    int Select(int first = 3, int second = 4);
    int Select(bool enabled);
}

struct Selector : ISelect
{
    public int Select(bool other) => 0;
    public int Select(int left = 30, int right = 40) => left + right;
}

static int Read<T>(ref T value) where T : ISelect => value.Select(second: 4);
// Read(ref selector) 得到 7；selector.Select() 得到 70。
```

接口可以声明多个同名的非泛型实例方法，包括泛型接口中的成员。实现接口的普通 class／struct 也可声明普通或泛型方法重载；接口方法自身的类型参数、约束及静态实现匹配由 [RFC 0169](0169-generic-interface-methods.md) 接续；static abstract 方法及同名静态／实例组的分别调用见 [RFC 0170](0170-static-abstract-interface-methods.md)。

声明签名沿用 RFC 0158／0159：形参数量、类型、按值与引用模式参与区分；返回类型、参数名、可选值、接收者只读性、元组元素名以及 in/ref/out 之间的差异不能单独区分签名，重复报 SHP1003。

## 实现匹配

接口的每个声明分别按源码名称和完整签名查找实现，不使用内部重载编号或声明顺序。实现必须为 public 方法，静态／实例形式与契约一致；显式形参类型／模式、返回类型／模式精确匹配；泛型方法的元数和约束按 RFC 0169 匹配。泛型拥有者中的非泛型成员可以实现构造后的泛型接口。只读接口接收者要求只读实现；只读实现可以满足可写接口接收者。

实现类型可以增加同名重载，接口也可以使用与实现不同的参数名和默认值。额外重载不能改变约束调用已经选定的契约。缺少任一实现、实现为私有或静态／实例形式不符、模式或返回类型不匹配报 SHP3041；未使用的实现也检查。

已有 getter／索引器匹配、Copy 自动属性及记录合成成员映射保持原规则，普通属性不重载，索引器重载由 [RFC 0232](0232-indexer-overloads.md) 接续；记录方法及合成入口的重载共存见 [RFC 0164](0164-record-method-overloads.md)。

## 约束调用选择

接口继承先按名义身份去重，再沿用最具体声明查找。菱形继承中的共同祖先只计算一次；派生接口声明同名成员时仍隐藏祖先的同名组。当前仅对查找后属于同一接口的成员组进行重载选择；无继承关系的多个接口留下同名成员时仍报 SHP3042，即使其签名不同也不合并候选。

候选先按实参数量、接口形参名、可选值和 in/ref/out 模式筛选，再按已有类型转换、可选参数及按值／省略 in 并列规则选择。返回上下文和接收者可写性不参与候选优劣排序；选定后继续检查接收者权限、稳定借用位置、确定赋值、拥有转交和输出初始化，不能为了绕过这些错误改选方法。

没有适用重载报 SHP1004，没有唯一更优者报 SHP3063。未重载接口方法保留原来的调用检查路径。

## 开放模板与具体化

开放体使用以类型参数为接收者的分析签名，保存选中的接口声明以及其词法类型参数环境。具体化时替换该声明的完整签名，再查找具体 public 实现。泛型拥有者、泛型方法和 static 局部函数中的类型参数同名遮蔽不会把不同词法参数混为一项。

```csharp
interface IByte { int Select(byte value); }
struct Selector : IByte
{
    public int Select(int value) => 3;
    public int Select(byte value) => 7;
}
static int Read<T>(ref T value) where T : IByte => value.Select(1);
// Read(ref selector) 为 7；selector.Select(1) 为 3。
```

接口与实现中不同的重载声明顺序、实现额外增加的更优转换，以及不同具体类型中的重载编号，均不能改变已经检查的模板目标。具名实参位置和省略默认值继续取自选中的接口声明；直接调用具体方法则使用实现声明。

接收者先求值一次，其他显式实参按源码顺序求值，再按接口形参位置传递，默认值在编译期补入。保持原有 HirCall／LirCall，没有运行时重载解析、接口方法表、装箱、转发包装对象或泛型字典；分析签名不进入最终 HIR／LIR 函数集合。

## 借用契约和边界

每个借用返回声明独立遵循 [RFC 0075](0075-interface-borrow-contracts.md) 的 BorrowedFrom 来源约束。按签名把契约附加到对应实现，即使其重载顺序相反也必须逐项检查。开放调用保守保护接口承诺的完整来源集合，具体实现可以收窄来源，不能返回契约之外的来源。普通值、拥有返回、ref／ref readonly、视图及既有借用聚合继续使用各自规则。

静态抽象 get 属性见 [RFC 0171](0171-static-abstract-interface-properties.md)。仍不支持默认实现、static abstract 运算符、显式接口实现、动态接口值／装箱、无关接口同名组的合并选择、普通属性或局部函数重载。隐式 Deconstruct 重载选择由 [RFC 0162](0162-deconstruct-overloads.md) 接续，沿选中接口签名静态分派，并保留具名位置模式的接口输出名称。隐式 Slice 重载及其接口匹配见 [RFC 0163](0163-list-slice-overloads.md)。完整跨目标上下文推断继续待实现，不把本子集写成完整 C# 成员查找。

## 验证和示例

InterfaceOverloadTests 检查 C# 共同结果、HIR 资源计数、LLVM 生成、少量 Dev／Release 原生执行、错误拒绝及直接实现调用结构。覆盖重排、实现额外重载、具名／可选值、求值顺序、泛型拥有者与局部类型参数环境、继承、in／out、拥有输出及借用来源。

实际批次和未完成检查见[进度](../进度.md)，可运行代码见[接口重载示例](../../examples/interface-overloads/README.md)。共同语义差分、资源计数和直接调用结构不代替以 Rust 为主对照的运行性能、内存或编译速度验收。
