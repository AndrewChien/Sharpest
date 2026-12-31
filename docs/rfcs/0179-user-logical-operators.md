# RFC 0179：用户真假判断与短路逻辑

状态：原型。接续 [RFC 0172](0172-user-defined-operators.md)、[RFC 0173](0173-static-abstract-interface-operators.md) 和 [RFC 0174](0174-user-defined-conversions.md)，补齐用户 true／false 及由 &／| 组合的 &&／||。运行性能、内存和生成代码质量仍以 Rust 为主要验收对照。

## 声明与条件上下文

普通／泛型 class、struct、只读位置记录和既有只读 ref struct 可以声明 public static 的 true／false；接口可声明对应 static abstract 契约，参数须满足既有接口自身约束。真假运算符只有一个按值／in 参数，必须返回 bool，并提供参数类型及模式匹配的配对声明。借用聚合沿既有限制按值传递句柄，不开放 in 借用句柄。两者可以同时返回 false，也可以同时返回 true，编译器不假定它们互为否定。

```csharp
readonly record struct Decision(int Value)
{
    public static bool operator true(in Decision value) => value.Value > 0;
    public static bool operator false(in Decision value) => value.Value < 0;
    public static Decision operator &(Decision left, Decision right) => right;
    public static Decision operator |(Decision left, Decision right) => right;
}

Decision pending = new(0);
Decision selected = pending && new Decision(7); // pending 并非确定为假，继续求右侧
int answer = selected ? selected.Value : 0;
```

if、while、do、for、?:（含条件 ref）及已有 switch 守卫通过共同条件绑定路径处理：优先使用隐式 bool 转换；没有该转换时调用适用的 operator true。真假协议不生成 implicit bool 或 !，因此 bool 变量赋值、普通 bool 参数及逻辑非不能仅凭 true／false 通过。

true／false 不自动提供可空提升。struct 显式声明自身可空参数时，仍按该普通签名执行并由函数体处理 null；它可以参与已有普通一元重载选择及条件判断。非可空真假声明不能让 T? 自动成为条件。

## &&／|| 的选择和求值

不直接声明 && 或 ||。绑定 a && b／a || b 时，先按 a & b／a | b 选择用户运算符；选中函数必须为非提升形式，两个参数和结果同为声明类型或受约束的自身类型 T。可空参数／结果形式及自动提升的 &／| 不能成为短路逻辑。已选用户 &／| 不满足要求时直接诊断，不能改走 implicit bool 来掩盖错误；没有适用用户候选时，继续使用已有的 bool 转换及内建短路路径。

保存转换后的左值，只求值一次。&& 调用 operator false 检查它，|| 调用 operator true；判断为 true 时直接返回保存的左值。否则才求右值、执行右侧参数转换，并以保存的左值和右值调用已选 &／|。判断函数不能用逻辑非或另一个真假函数替代。两个真假函数都返回 false 的状态会继续执行右侧。

左右源码、操作数转换和短路判断使用独立绑定位置。泛型开放体保存普通声明或接口契约及其词法环境，具体化保持原目标。条件原先选中 true 时，具体类型新增的 implicit bool 不能覆盖它；原先选中内建 bool 逻辑时，具体类型新增的 &／| 也不能触发重新选择。不引入接口值、装箱或运行时分派表。

## 所有权和借用结果

真假函数按值接收拥有输入时会消费它，in 参数只读借用。单独条件判断可以消费拥有值；之后再次使用原值仍报移动后使用。

短路运算保存的左侧拥有值必须能在判断之后继续转交给短路结果或二元函数。按值真假函数已消费该值时拒绝这类表达式，不能因某条运行路径没有读取它而隐式克隆。可用 in true／false 检查后再转移所有权。二元函数的按值／in 模式仍分别表示移动／借用；短路分支转交左值，继续分支按调用规则生成结果，并清理尚存的左侧拥有资源。右侧未执行时不构造、不转换，也不产生需要清理的资源。原有拥有数组／视图元素及自动属性的移出限制继续适用。

未知泛型 T 不自动取得 Copy；unmanaged 约束可提供已有的 Copy 证明。仅 struct 约束仍不能绕过移动检查。右侧潜在消费遵守现有控制流合并规则，不能凭某次运行发生短路就继续使用可能已移动的值。

只读 ref struct 结果保存借用来源，合并短路左分支和实际二元调用的来源；从结果的 ReadOnlySpan 元素转发只读引用仍指向底层存储。返回借用结果须由借用参数或独立静态来源锚定，局部拥有存储不能逃逸，活跃结果继续阻止实际来源被替换。

## 实现和验证边界

真假声明复用普通一元运算符收集、配对、重载和接口实现检查。短路表达式复用 HirLiftedOperation 的局部快照作用域、HirConditional 及普通 HirCall／LirCall，不新增 HIR／LIR 节点种类或运行时包装。快照降低与来源分析扩展到既有借用聚合结果，保留存储来源和作用域清理。解释器独立执行既有快照及条件节点。

语义参照 C# 表达式规范 §12.16、§12.26；UserLogicalTests 使用仓库固定 Roslyn C#12 核对共同结果，另核对 HIR 分配／释放、LLVM 生成、直接和条件调用共用函数，以及少量 Dev／Release 原生执行。覆盖非互补真假、循环及守卫、条件 ref、左右转换、泛型目标保持、拥有资源和借用结果。负例覆盖非法声明、错误协议、可空误提升、移动后使用及来源失效。实际范围、失败及修正记入[进度](../进度.md)，可运行代码见[示例](../../examples/user-logical-operators/README.md)。

checked 声明见 [RFC 0181](0181-user-checked-operators.md)，其允许符号不包含真假或位逻辑；引用返回运算符、接口默认实现／static virtual、显式接口实现和跨包泛型 IR 仍未开放。既有完整 C#／BCL 兼容和健全性评审边界继续适用；本功能不构成 Rust 性能／内存、相对 GC 性能或编译速度验收。
