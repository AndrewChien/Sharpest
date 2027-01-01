# RFC 0092：struct 构造具名与可选实参

状态：原型。扩展 RFC 0058、0059、0069，将 RFC 0090／0091 的参数映射及受限默认值规则用于已有 struct 构造，不增加原生调用协议。

## 声明和调用

普通 struct、用户泛型 struct 及已有 readonly ref struct 的显式构造支持按值可选参数和 `name: expression`。名称区分大小写，转义标识符按实际名称匹配。必需参数在全部可选参数之前；重复／未知名称及乱序具名之后的位置实参报 SHP3049，非零实参调用缺少必需参数或过多实参报 SHP1004。class 显式构造及其零实参选择由 [RFC 0096](0096-class-constructors.md) 接续。in/ref/out 参数模式及 in 默认值由 [RFC 0153](0153-constructor-reference-parameters.md) 扩展。多个构造按 [RFC 0154](0154-constructor-overload-shapes.md) 收集候选，已有类型转换排序及泛型选择保持见 [RFC 0155](0155-constructor-overload-conversions.md)。params 数组见 [RFC 0257](0257-parameter-arrays.md)，同类型 this 构造链见 [RFC 0157](0157-this-constructor-chains.md)。参数属性、其他参数修饰符、完整上下文重载推断、base 构造链和记录显式构造仍不支持。

```csharp
struct Position {
    public int Offset;public int Row;public int Column;
    public Position(int offset,int row=7,int column=3){Offset=offset;Row=row;Column=column;}
}
Position value=new(column:9,offset:1); // Offset=1, Row=7, Column=9
```

原位具名后可接位置实参；出现乱序具名后只能继续具名。目标类型化 new/default 使用名称对应的形参类型。泛型构造不独立推断类型实参，继续由已写出的类型或目标类型决定实际 struct 类型。

## 默认值和零参数边界

受限默认值与方法相同：在声明环境检查常量、字符串字面量、null、default/default(T)，不能引用调用者局部、调用函数／getter 或构造资源；未使用声明及开放泛型也检查。必需形参出现在可选形参之后报 SHP3050。其他诊断沿用类型不匹配、非法默认值及不支持常量的现有规则。

无约束 T 或仅 struct 约束不因默认值而取得默认初始化能力；unmanaged T 可使用已有 default(T) 能力。具体泛型类型在自身类型参数环境绑定默认值。默认值不隐式放宽非空拥有者、借用视图或只读存储规则。

保留原 struct 零参数选择：存在显式无参数构造时执行它；只有带参构造时，`new S()`／`new S { ... }` 仍使用值类型默认构造，即使所有形参都有默认值，也不调用带参构造。不具备合法默认状态的字段仍须有效初始化。访问私有带参构造的具名调用继续检查权限；绕过它的合法默认构造不因此变成私有。default(S)、default 和数组默认元素始终不执行用户构造。已有 readonly ref struct 不具备默认构造能力，必须提供合法借用输入。

## 求值、所有权和表示

先按源码顺序各求值一次显式实参，再按形参顺序补入省略的纯默认值，然后执行构造体，最后按源码顺序执行对象初始化器。先求值的 Copy 值保持快照；拥有实参在求值位置移动。借用输入在后续实参期间保持有效，不能通过调换名称隐藏移动后读取、重复消费、未初始化读取或来源失效。

HIR 构造仍包含一个普通 HirCall：Arguments 按形参顺序存储，仅在实际重排时保存 ArgumentEvaluationOrder。解释器、LIR、借用返回和原生后端复用现有普通调用；形参编号及借用来源不跟随源码名称顺序重编号。readonly ref struct 返回继续保守保留全部借用形参来源，最后使用后恢复权限。默认值和名称映射只属于编译期，不向原生 ABI 增加名称、表、隐藏参数或运行时分派。

## 验证边界

验证同源码 C#／HIR／O0/O2 原生结果、六种名称排列、值快照、初始化器次序、泛型与目标类型化、零参数选择、非法未使用默认值、只读借用聚合和所有权拒绝。资源夹具使用已有四配置原生观察检查实际分配／释放次序。

Rust 仍是原生代码主对照；比较具名／省略与显式位置 Sharpest 双版本，独立标量输入 oracle 检查完整返回值。实际代码相同仅证明所检内核未观察到额外机器码，不等于吞吐、进程内存或编译速度验收。见[探针](../../benchmarks/constructor-arguments/README.md)与[示例](../../examples/constructor-arguments/README.md)。
