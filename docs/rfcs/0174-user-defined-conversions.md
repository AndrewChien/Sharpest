# RFC 0174：用户定义隐式／显式转换

状态：原型。接续 [RFC 0172](0172-user-defined-operators.md) 的用户运算符及现有参数转换规则，让源代码中的 public static implicit／explicit operator 参与赋值、返回、参数、元组和强制转换。运行性能、内存及生成代码质量仍以 Rust 为主对照。

## 声明

普通／泛型 class、struct、readonly record struct 可声明带块体或表达式体的转换。转换自身没有方法类型参数，泛型来自拥有类型。

```csharp
readonly record struct Distance(int Value)
{
    public static implicit operator Distance(int value) => new(value);
    public static explicit operator int(Distance value) => value.Value;
}
```

声明必须 public static，位于非静态类型中，并有一个按值或 in 参数。参数不能有默认值、属性或 ref/out/params 等其他模式；借用句柄参数沿既有规则按值重借用，不开放 in 借用句柄。转换结果按值返回；已有 readonly ref struct 可声明借用聚合工厂转换。

去掉可空包装后的源与目标必须不同，至少一端须精确为声明类型。规则先在泛型定义环境检查；具体化后两端变成同一类型不否定原声明。相同源／目标对不能靠 implicit／explicit、形参名或参数模式重复声明。非法形状报 SHP3065，重复签名报 SHP1003；未使用的声明及开放函数体也接受检查。

## 查找与选择

按源及目标的声明类型收集转换，查找时去掉可空包装并去重。隐式上下文仅考虑 implicit；显式强制转换同时考虑 implicit 和 explicit。已有标准转换优先，开放体已经保存的用户转换身份除外。

一次转换只能包含一个用户转换函数；它之前和之后只能使用受支持的标准转换。隐式转换的前后步骤须沿隐式方向，显式转换可使用该隐式关系的反向步骤，例如先缩窄数值输入，或把转换结果缩窄到目标类型。不把枚举与数值之间的转换加入用户转换的前后步骤；相同枚举的可空包装允许。不能通过 A→int 和 int→B 两个用户声明自动组成 A→B。

选择先查源／目标的精确匹配，再按适用标准转换关系选出最具体的源及目标；同签名下普通声明优于自动提升候选。不存在唯一声明时报 SHP3066。普通方法及构造重载复用这些隐式转换关系排序；返回上下文不参与普通方法的重载排序，用户转换结果也不参与泛型类型实参推断。显式 in/ref/out 实参仍要求原有的精确类型及位置规则。

支持赋值、返回、普通／重载方法与构造参数、数组元素、条件表达式结果和元组元素的现有目标上下文。元组值转换、声明解构和赋值解构为每个嵌套叶保存独立绑定。可隐式转为 int／bool 的值还可进入现有内建算术、一元和逻辑路径；&&／|| 保持短路，条件可使用隐式 bool 转换。true／false 及用户 &&／|| 协议由 [RFC 0179](0179-user-logical-operators.md) 接续，条件仍优先隐式 bool 转换。

## 可空转换

当声明的输入及结果都是非可空值类型时，可在可空输入到可空输出的上下文中使用自动提升形式。输入只求值并保存一次；null 直接生成目标 null，有值时解包、调用一次转换并包装结果。显式强制转换也可解包可空输入或缩窄可空数值结果，沿已有空值访问的失败约定。

直接声明可空输入或结果的转换沿其声明执行。例如 operator int(N? value) 可以接收 null 并返回自定结果，不能把它误当作自动传播 null 的提升形式。没有新增运行时转换表或包装对象；可空表示沿现有标签及负载布局。

## 泛型绑定与资源

开放泛型体保存所选转换声明及是否提升，具体化映射到同一声明，不重新选择额外适用候选。即使具体化后出现标准恒等转换，也不能绕开原先选中的函数：

```csharp
struct N<T>
{
    public int Value;
    public static implicit operator N<int>(N<T> value) => new() { Value = 7 };
}

static N<int> Read<V>(N<V> value) => value;
```

Read(new N<int>() { Value = 0 }) 的 Value 为 7。元组及解构通过源码位置和叶路径分别保留选择，缓存已转换实参也不能再次执行同一转换。

转换函数复用 HirCall／LirCall，提升复用已有快照、标签测试及条件节点。按值拥有输入被消费，拥有结果按普通函数规则转交和释放；in 输入只读借用。视图及借用聚合结果继续追踪实际来源，局部存储逃逸、移动后使用和活跃视图下替换来源仍拒绝。声明 implicit 不赋予 Copy、隐式克隆或共享所有权能力。

## 当前边界与验证

静态抽象接口转换由 [RFC 0175](0175-static-abstract-interface-conversions.md) 接续，按受约束类型参数保留契约并直接分派；checked 显式转换见 [RFC 0181](0181-user-checked-operators.md)；显式接口转换及引用返回转换仍未开放。普通运算符的自动可空提升见 [RFC 0176](0176-lifted-user-operators.md)；复合赋值的隐式结果转换见 [RFC 0177](0177-user-compound-assignments.md)，前后置 ++/-- 见 [RFC 0178](0178-user-increment-operators.md)，true／false 和用户 &&／|| 见 [RFC 0179](0179-user-logical-operators.md)。类型范围及标准前后转换限于当前编译器已实现的子集，不承诺完整 C# 转换解析或 BCL 兼容。

UserConversionTests 用固定 Roslyn C# 12 检查共同值语义，用独立 HIR 检查结果及分配／释放计数，并验证 LLVM 生成。覆盖泛型目标保持及恒等重合、可空传播和声明可空签名、候选排序、元组与解构路径、内建运算回退、单次求值、拥有输入／结果、in 借用、视图及借用聚合。负例覆盖未使用声明、歧义、连续用户转换、精确参数模式、未调用模板和来源失效；少量 Dev／Release 原生执行检查关键资源路径。

可运行代码见[用户转换示例](../../examples/user-conversions/README.md)，实际批次、失败修正和验证范围记入[进度](../进度.md)。这些功能检查不构成 Rust 性能、峰值内存、GC 性能、编译速度或完整语言验收。
