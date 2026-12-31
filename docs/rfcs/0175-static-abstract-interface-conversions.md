# RFC 0175：静态抽象接口转换

状态：原型。接续 [RFC 0174](0174-user-defined-conversions.md) 的用户转换及 [RFC 0173](0173-static-abstract-interface-operators.md) 的静态约束分派。泛型体可按接口契约构造或提取值，具体化后沿普通直接调用生成原生代码。运行性能、内存及生成代码质量仍以 Rust 为主对照。

## 声明与实现

用户泛型接口可声明无函数体的 static abstract implicit／explicit 转换，接口成员隐式 public，也可显式 public：

```csharp
interface IDistance<T> where T : IDistance<T>
{
    static abstract implicit operator T(int value);
    static abstract explicit operator int(T value);
}

readonly record struct Distance(int Value) : IDistance<Distance>
{
    public static implicit operator Distance(int value) => new(value);
    public static explicit operator int(Distance value) => value.Value;
}

static T Create<T>(int value) where T : IDistance<T> => value;
static int Read<T>(T value) where T : IDistance<T> => (int)value;
```

接口转换必须同时 static、abstract，并且没有块体或表达式体。去掉可空包装后的源与目标须不同，至少一端为具有声明接口自身约束的类型参数，自身关系沿现有接口约束检查。单个按值／in 输入、无默认值及参数属性、非 void 按值结果、重复源／目标规则沿 RFC 0174。非法形状报 SHP3065，重复签名报 SHP1003；未使用声明也检查。

class／struct 的实现为普通 public static 转换，按 implicit／explicit 种类、完整源与目标类型及参数模式精确匹配。普通方法、另一种转换或模式／结果不符的声明不能充当实现，缺少实现报 SHP3041。泛型拥有类型先在定义环境匹配，再映射具体成员；代入后不同开放签名相同，不能改变实现声明身份。只读位置记录也可实现转换。

## 候选与排序

先按 RFC 0174 从普通命名源／目标类型收集适用转换；只要此组非空，就不与接口候选混合。该组为空时，从源或目标为类型参数的一端取得接口转换候选。隐式上下文只考虑 implicit，显式强制转换同时考虑 implicit 和 explicit。

隐式转换查找源类型参数的接口闭包，包括基接口；目标类型参数则只查其直接有效接口集合。显式转换两端均查接口闭包。例如 T 仅约束到继承 I<T> 的 J<T>，而 int→T 转换只声明在 I<T> 时，返回 value 不能使用这项隐式转换，返回 (T)value 可以。这一差别由固定 Roslyn C#12 差分用例核对。

接口菱形按声明身份去重；不同接口的转换不按普通方法的同名组提前拒绝，先筛适用签名，再按已有源／目标最具体规则排序。无关签名可以共存，同样适用而没有唯一更优者报 SHP3066。接口默认实现及显式接口实现仍未开放，不引入相应的运行时或成员隐藏协议。

前后步骤只能使用受支持的标准转换，不连续调用两个用户函数。已有标准转换优先，但不能绕过开放体保存的转换。赋值、返回、方法／构造实参、元组及解构复用现有上下文；显式 in/ref/out 实参仍要求精确类型。转换结果不用于反推泛型实参。

## 绑定、具体化与可空值

开放体保存转换接口声明、词法类型环境、提供约束的源／目标一端及提升标志。具体化后按原契约寻找实现，不重新选择实现类型新增的转换；即使具体化后源与目标相同，也执行原转换函数。泛型拥有类型、拥有者已具体化而方法仍开放、成员及局部函数均沿此规则。元组和解构各嵌套叶分别保存绑定。

接口中声明的值类型输入与结果，在已有 struct／unmanaged 类别约束证明允许时，支持 RFC 0174 的可空提升。null 保留为空且不执行提升的转换，拥有负载沿原协议移动及释放。直接声明可空参数／结果的接口转换保持自身调用语义，不自动跳过 null。

接口及分析代理不进入最终 HIR 函数体或类型布局。具体调用使用现有 HirCall／LirCall，与直接转换复用同一实现，不增加接口对象、装箱、运行时字典、动态方法表或转换包装对象。

## 所有权与借用来源

按值拥有输入沿移动语义，接口约束不赋予 Copy 能力；in 输入沿只读借用，具体实现必须匹配参数模式。未调用泛型体也不能重复消费拥有输入。拥有结果直接转交，借用结果仍由来源检查保护。

接口转换返回视图或借用聚合时，须用 return 目标声明 BorrowedFrom：

```csharp
interface IView<T> where T : IView<T>
{
    [return: Sharpest.CompilerServices.BorrowedFrom("value")]
    static abstract implicit operator System.ReadOnlySpan<int>(in T value);
}
```

形参名按位置映射到实现，可以不同；没有实例接收者，不能声明 this 来源，普通按值拥有输入也不能成为来源。无输入的 BorrowedFrom 承诺独立静态来源。缺少契约报 SHP3040，非法契约报 SHP3043，实际实现超出来源承诺报 SHP3044；局部来源逃逸及活跃视图下替换来源仍拒绝。具体实现的来源推断与开放调用的保守来源协议沿既有接口规则。

## 当前边界与验证

本功能仅处理用户源码接口，未导入 BCL 泛型数学接口。checked 显式转换及契约分派见 [RFC 0181](0181-user-checked-operators.md)；显式接口转换、接口默认实现／static virtual、引用返回转换和动态接口值仍未开放。普通一元／二元运算符的自动可空提升见 [RFC 0176](0176-lifted-user-operators.md)；用户复合赋值与结果转换见 [RFC 0177](0177-user-compound-assignments.md)；前后置增减见 [RFC 0178](0178-user-increment-operators.md)；true／false 及用户 &&／|| 见 [RFC 0179](0179-user-logical-operators.md)，保留条件及短路的既有转换选择；不承诺完整 C# 或 BCL 兼容。

InterfaceConversionTests 使用固定 Roslyn C#12 共同值、独立 HIR 结果与分配／释放计数和 LLVM 生成。覆盖源／目标分派、普通候选优先、转换种类、数值前后步骤、继承与菱形、泛型实现及签名重合、恒等重合、局部函数和部分具体化、元组／解构、可空传播、拥有输入／结果、in 借用及视图。结构检查核对直接与约束转换复用实现，少量 Dev／Release 原生执行检查关键资源路径；负例覆盖未使用声明、模式／种类不符、歧义、来源失效和重复消费。

可运行代码见[静态抽象接口转换示例](../../examples/interface-conversions/README.md)，实际短测范围、首次失败及修正记入[进度](../进度.md)。这些检查不替代 Rust 主对照的吞吐、峰值内存、GC 性能、编译速度或完整语言验收。
