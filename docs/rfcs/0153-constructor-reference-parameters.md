# RFC 0153：构造函数的 in／ref／out 参数

状态：原型。扩展 [RFC 0058](0058-struct-constructors.md)、[RFC 0059](0059-readonly-ref-structs.md)、[RFC 0092](0092-constructor-arguments.md) 和 [RFC 0096](0096-class-constructors.md)，将既有方法参数模式用于构造函数。

## 声明与调用

普通／泛型 class、struct 及受支持的 readonly ref struct 构造支持按值、in、ref 和 out 参数。每种模式的移动、只读、独占访问与输出初始化含义和普通方法相同；in 保护可达存储，不能因 C# 的浅只读习惯而修改其拥有负载。

```csharp
readonly struct Snapshot
{
    public int Value { get; }
    public Snapshot(in Leaf input) { Value = input.Value; }
}

struct Advance
{
    public int Value;
    public Advance(ref int next, out int previous)
    {
        previous = next;
        Value = next;
        next++;
    }
}

Leaf item = new() { Value = 7 };
Snapshot snapshot = new(in item); // item 保持拥有权
int next = 7;
Advance value = new(previous: out var old, next: ref next);
```

in 可在调用点省略，也可接收按既有转换规则产生的临时值；显式 in、ref、out 需要同类型的稳定借用位置。ref／out 必须显式写出对应修饰符，支持字段、元素、借用调用位置、具名实参，以及 out var、显式类型声明和丢弃。不放宽自动属性取址、只读位置、class this、迭代位置和来源重叠的既有限制。

按值及 in 可以声明受支持默认值，在声明环境检查并由调用点补齐；ref／out 默认值报 SHP3050。struct 的零参数 new 仍优先选择现有默认构造规则，即使显式带参构造的全部参数可省略，也不执行它；class 必须满足已声明构造。多个构造按 [RFC 0154](0154-constructor-overload-shapes.md) 收集候选，已有类型转换排序及泛型选择保持见 [RFC 0155](0155-constructor-overload-conversions.md)。同类型 this 构造链按 [RFC 0157](0157-this-constructor-chains.md) 转发已有输入和输出契约。params 数组及固定引用前缀见 [RFC 0257](0257-parameter-arrays.md)；scoped 参数及返回聚合的来源排除见 [RFC 0258](0258-scoped-parameters.md)，ref readonly 参数、参数属性、完整上下文重载推断、base 构造链和记录显式构造仍未开放。

## 顺序、输出和资源

显式实参按源码顺序保存值或实际地址，再按形参顺序调用。Copy 按值输入保存快照，in 输入保持只读借用，ref／out 使用既有两阶段独占协议；后续实参不能让早先借用位置失效。默认值在显式实参之后按形参顺序补齐，无副作用或运行时默认值分派。

构造体执行前按既有 out 协议处理旧拥有值；所有正常返回路径必须完整初始化输出，ref 参数中移出的拥有值也必须恢复。构造返回的拥有结果与输出值各有独立拥有责任，不能把同一资源交给二者。out 丢弃获得的拥有值在完整表达式结束时释放。构造自身字段的完整性检查、声明初值和对象初始化器顺序保持。

## 借用结构的构造结果

readonly ref struct 构造至少需要一个按值视图／借用聚合，或一个 in/ref 输入。只读视图字段可以借用 in/ref 拥有数组等输入，不需要调用者先显式建立中间视图。

```csharp
readonly ref struct Row
{
    public ReadOnlySpan<int> Values { get; }
    public Row(in int[] input) { Values = input; }
}

static Row Read(in int[] input) => new(in input);
```

构造结果继续保守关联全部按值借用值和 in/ref 输入，即使某一输入仅用于计算普通字段，也不独立缩短其寿命。构造接收者的字段安装及返回使用相同集合；真实字段值和指针仍从实际存储读取。输出参数、按值拥有参数、本地拥有者和临时存储不能成为返回借用来源。in 的省略参数或临时输入一旦可能成为返回来源，也继续拒绝延长寿命。

视图／借用聚合句柄本身的 in/ref/out 参数仍报 SHP3013，按值形式继续使用既有再借用规则。普通 class／struct 也不能借此存储借用字段。最后一个结果或派生使用结束后恢复输入权限；活跃时禁止覆盖、移动或修改任一来源。

## 表示与验证

构造和方法共用实参模式绑定，复用 HirBorrowArgument、普通 HirCall、LIR 的引用／输出 ABI 和确定赋值检查。借用构造接收者补齐 in/ref 参数的编译期来源，不增加对象字段、运行时来源表、共享计数、分配或新的 IR 操作。

ConstructorReferenceTests 用实际 C# 的共同结果、独立 HIR 资源计数和部分 Dev／Release 原生执行检查参数模式、具名映射、泛型、默认值、out 声明／丢弃、拥有值替换、借用结果及拒绝逃逸。相关方法调用与旧构造定向回归覆盖共用绑定路径。本轮不新增长性能测试或 Rust 机器码比较，不声称吞吐、进程内存或编译速度达标；实际失败与验证范围见[进度](../进度.md)，用法见[示例](../../examples/constructor-references/README.md)。
