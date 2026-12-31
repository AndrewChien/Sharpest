# RFC 0154：多个构造函数与唯一候选选择

状态：原型。扩展 [RFC 0058](0058-struct-constructors.md)、[RFC 0059](0059-readonly-ref-structs.md)、[RFC 0092](0092-constructor-arguments.md)、[RFC 0096](0096-class-constructors.md) 和 [RFC 0153](0153-constructor-reference-parameters.md)。当前接通按实参个数、名称和参数模式唯一确定目标的构造调用，完整类型转换排序仍待实现。

## 声明和选择

普通／泛型 class、struct 和受支持的 readonly ref struct 可以声明多个实例构造。每个构造分别检查访问权限、默认值、正常返回初始化、拥有值恢复和借用来源；未使用的构造和开放泛型声明也必须通过检查。

```csharp
readonly struct Ticket
{
    public int Value { get; }
    public Ticket() { Value = 0; }
    public Ticket(int value) { Value = value; }
    public Ticket(ref int next, out int previous)
    {
        previous = next;
        Value = next;
        next++;
    }
}

int next = 7;
Ticket empty = new();
Ticket direct = new(value: 7);
Ticket issued = new(previous: out var old, next: ref next);
```

零实参调用若存在显式无参数构造，选择该构造。struct 没有显式无参数构造时继续采用默认构造，带参构造的默认值不改变此规则；default 和数组默认初始化始终不执行用户构造。class 没有显式无参数构造时，必须满足某个已声明构造的必需参数，不能绕过构造。

其余多构造调用先逐个检查实参是否能够映射到形参：个数不能超出，必需参数必须齐全，具名映射遵守既有名称、重复和位置顺序规则。按值形参接受无修饰符实参，in 接受省略或显式 in，ref／out 要求对应修饰符。筛选不绑定实参表达式，也不根据表达式类型判断转换。只有一个候选时，检查它的访问权限，然后按该目标正常绑定实参和默认值；随后仍须通过类型、位置、确定赋值和所有权检查。

没有候选报 SHP1004；有多个候选报 SHP3060。候选集合包含私有构造，权限在唯一选择后检查，因此当前比完整 C# 重载解析更保守。只有一个构造的调用继续保留既有具名实参等详细诊断。

```csharp
struct Choice
{
    public Choice(int number) { }
    public Choice(bool flag) { }
}

Choice a = new(number: 7); // 名称确定唯一目标
Choice b = new(flag: true);
// Choice c = new(7);     // SHP3060：尚不按 int／bool 类型筛选
```

同样，按值与 in 同时匹配省略修饰符的实参、多个候选的默认参数造成重叠，或需要比较数值／视图转换优先级时，都不会按声明顺序或较少默认参数数目选取。显式 in、不同形参名称或不同实参数量可以在符合现有规则时消歧。普通方法重载、params、构造链、记录显式构造和构造失败恢复仍未开放。

## 签名和泛型

构造声明不能仅用参数名称、默认值、元组元素名称或 in／ref／out 彼此间的差异区分签名；重复签名报 SHP1003。按值和引用模式之间可以区分。嵌套在数组、泛型、委托等类型中的元组元素名同样不影响重复检查。

重复签名在开放声明上判断，泛型替换后偶然相同不算重复声明，例如 S<T>(T item) 和 S<T>(int code) 可以共存。调用仍须由当前支持的实参映射唯一确定，不因具体化而重新按类型选择。各构造通过声明序号关联自身的泛型模板，保留各自的默认值和完整借用返回来源；第二个及后续构造不能复用第一个构造的来源集合。

## 求值、表示和验证

选定目标后复用既有 HirCall、具名映射和参数模式绑定：显式实参按源码顺序各求值一次，再按形参顺序传递；默认值在其后补齐。目标类型化 new、lambda、方法组及 out var 由唯一目标提供上下文。成员声明初值、构造体和对象初始化器的顺序、覆盖释放及借用保护保持。

选择发生在编译期，生成对具体构造函数的直接调用，不增加运行时重载表、对象字段、包装分配或新的 IR 指令。构造自身与其拥有成员的分配继续依实际操作决定。

ConstructorOverloadTests 以共同子集的实际 C# 结果、独立 HIR 分配／释放计数、LLVM 生成、部分 Dev／Release 原生执行和非法调用检查覆盖上述范围。旧构造及共用具名绑定路径做定向回归。实际验证范围见[进度](../进度.md)，用法见[示例](../../examples/constructor-overloads/README.md)。这些短检查不替代以 Rust 为主对照的整体性能、内存和编译速度验收。
