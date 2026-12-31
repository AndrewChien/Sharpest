# RFC 0173：静态抽象接口运算符

状态：原型。接续 [RFC 0172](0172-user-defined-operators.md) 的用户一元／二元运算符及 [RFC 0170](0170-static-abstract-interface-methods.md) 的静态约束分派。泛型体可使用约束允许的运算符，具体化后沿普通直接调用生成原生代码。运行性能、内存及生成代码质量仍以 Rust 为主对照。

## 声明与实现

用户泛型接口可声明无函数体的 static abstract 一元／二元运算符，例如：

```csharp
interface IAddition<T> where T : IAddition<T>
{
    static abstract T operator +(T left, T right);
}

readonly record struct Distance(int Value) : IAddition<Distance>
{
    public static Distance operator +(Distance left, Distance right)
        => new(left.Value + right.Value);
}

static T Add<T>(T left, T right) where T : IAddition<T> => left + right;
```

接口运算符隐式 public，也可显式 public；必须同时声明 static、abstract，并且没有块体或表达式体。至少一个操作数须为具有该声明接口自身约束的类型参数，自身约束可经接口继承闭包满足。没有自身约束的 interface I<T> 不能仅凭 T 形参声明运算符。接口值类型本身仍未开放。

支持符号、元数、非 void 按值结果、按值／in 参数限制及比较配对沿 RFC 0172。==／!=、<／>、<=／>= 须有参数类型、模式和返回类型匹配的配对。接口形状或配对非法报 SHP3064，重复签名报 SHP1003；未使用声明也检查。

class／struct 的实现是 public static 运算符，按符号、元数、完整参数类型／模式和返回类型精确匹配；普通同名方法、其他符号或不同模式／结果不能充当实现，缺少实现报 SHP3041。泛型拥有类型按定义环境先匹配声明，再选择具体实例；两个不同开放签名在代入实际类型后相同，也不能改变原实现。readonly record struct 可以实现非相等运算符，用户替换记录合成相等入口仍拒绝。

递归自身约束先登记接口身份，再验证约束成员关系。例如 N<V> : IAddition<N<V>> 不会在 N<V> 的基接口表尚未建立时被提前拒绝；登记完成后仍检查每个接口实参，不能接受不满足约束的类型。

## 查找、选择与具体化

表达式的操作数各求值一次，按其声明类型收集候选。命名类型沿 RFC 0172 查找；类型参数从接口约束闭包取得同符号、同元数的静态抽象候选。继承和菱形去重沿既有接口规则，派生接口自己的同组声明隐藏祖先组；无关接口中的同组声明当前报 SHP3042，不按约束顺序合并。

适用性及排序复用现有参数转换规则；例如仅声明 T + byte 时，常量 7 可转换，普通 int 变量不能。返回上下文不参与排序；无适用候选报 SHP1004，没有唯一更优者报 SHP3063。仅 unmanaged 或没有对应接口约束的类型参数不自动取得算术／相等能力。

开放泛型体保存所选接口契约、词法类型环境及提供约束的操作数位置，具体化按原契约寻找实现。实现端额外提供更合适的重载不触发重新选择；实现声明次序也不决定绑定。泛型拥有者、其泛型成员和局部函数使用相同规则；拥有者已具体化而方法参数仍开放时，按保存的操作数位置及适用签名区分同一接口定义的不同实例。不借同名普通类型获取未声明能力。

相等／不等可用于元组逐元素比较，各嵌套叶路径独立保存接口契约。叶保留原始操作数语法，以正确处理常量转换；每个元素比较必须返回 bool，保持全部输入快照和随后短路的既有顺序。

接口声明及分析代理不进入最终 HIR 函数体或类型布局。具体调用使用现有 HirCall／LirCall，与直接调用复用同一实现，不增加接口对象、装箱、运行时字典、动态方法表或运算符包装对象。

## 所有权与借用来源

按值拥有输入沿移动语义，接口约束不赋予 Copy 能力；in 输入沿只读借用，具体实现必须匹配参数模式。未调用泛型体中的重复消费也拒绝。运算符结果可以为拥有值或已有视图／借用聚合；引用返回仍未开放。

接口借用结果必须使用 return 目标声明 BorrowedFrom 来源契约：

```csharp
interface IView<T> where T : IView<T>
{
    [return: Sharpest.CompilerServices.BorrowedFrom("left")]
    static abstract System.ReadOnlySpan<int> operator +(in T left, int ignored);
}
```

来源按接口形参位置映射，实现可使用不同形参名。没有实例接收者，不能声明 this 来源；普通按值拥有输入也不能成为借用来源。无参数的 BorrowedFrom 承诺独立静态来源。缺少契约报 SHP3040，非法契约报 SHP3043，实现返回超出承诺来源报 SHP3044。具体实现仍需通过普通借用返回安全检查，局部存储不能逃逸。

开放调用保守保护契约中的全部来源，具体化保留真实实现的来源及权限。视图活跃期间替换实际来源仍拒绝。元组非 Copy 快照沿只读借用，不能为了按值相等运算符移动拥有叶；可用 in 比较。

## 当前边界与验证

本功能只覆盖用户源码接口，未导入 BCL 泛型数学接口。普通用户转换及其可空提升见 [RFC 0174](0174-user-defined-conversions.md)；静态抽象接口转换见 [RFC 0175](0175-static-abstract-interface-conversions.md)；true／false 及用户 &&／|| 按 [RFC 0179](0179-user-logical-operators.md) 使用静态抽象接口契约并保留开放体选择；checked 运算符及契约分派见 [RFC 0181](0181-user-checked-operators.md)；接口默认实现／static virtual、显式接口实现及跨包泛型 IR 仍未开放。符合值类型资格的约束运算符可按 [RFC 0176](0176-lifted-user-operators.md) 使用可空提升，开放体保留接口契约及提升身份；用户复合赋值由 [RFC 0177](0177-user-compound-assignments.md) 接续，保存真实位置及已选契约；前后置增减由 [RFC 0178](0178-user-increment-operators.md) 接续，保留契约及拥有／借用边界；普通接口方法、属性及其各自边界沿原有契约。

InterfaceOperatorTests 使用固定 Roslyn C# 12 共同值、独立 HIR 分配／释放计数和 LLVM 生成，覆盖一元、二元、重载次序及额外候选、泛型实现与代入后签名重合、继承／菱形／派生契约、局部函数、不同元组叶、拥有输入和视图返回；负例覆盖未使用声明／模板、非法约束、模式／返回不匹配、配对、歧义及来源失效。结构检查确认直接与约束调用复用具体实现。少量 Dev／Release 原生执行核对拥有结果、视图及元组路径。

可运行代码见[静态抽象接口运算符示例](../../examples/interface-operators/README.md)，实际短测范围、首次失败和修正记入[进度](../进度.md)。这些检查不替代 Rust 主对照的吞吐、峰值内存、GC 性能、编译速度或完整语言验收。
