# RFC 0181：用户 checked 运算符与显式转换

状态：原型。在 [RFC 0180](0180-checked-arithmetic.md) 的内建溢出上下文上接入用户声明，复用既有所有权、重载、可空提升和泛型目标保持。运行性能、内存及生成代码质量仍以 Rust 为主对照。

## 声明及配对

现有可声明用户运算符的普通／泛型类型支持以下 C# 形式；源码接口可声明对应无体的 static abstract 契约：

```csharp
readonly record struct Count(int Value)
{
    public static Count operator +(Count a, Count b) => new(unchecked(a.Value + b.Value));
    public static Count operator checked +(Count a, Count b) => new(checked(a.Value + b.Value));
    public static explicit operator int(Count value) => value.Value;
    public static explicit operator checked int(Count value) => value.Value;
}
```

| 类别 | 允许 checked 的形式 |
| --- | --- |
| 一元运算符 | -、++、-- |
| 二元运算符 | +、-、*、/ |
| 用户转换 | explicit operator checked T |

checked 声明必须在同一类型中提供参数类型和返回类型匹配的普通声明，源码顺序不限。转换的普通配对必须是 explicit；implicit checked 不合法，同一源／目标的 implicit 与 checked explicit 也不能并存。普通声明可单独存在，不强制实现 checked。非法形状／缺少配对沿 SHP3064（运算符）或 SHP3065（转换），重复声明沿 SHP1003。

配对时不要求参数名称或按值／in 模式一致；每个声明保留自身的调用协议。例如普通版本可消费拥有输入，checked 版本则可借用同一类型的输入。此规则不改变接口实现匹配：实现仍须分别符合所实现普通／checked 接口成员的参数模式、类型及结果。既有运算符参数、访问权限、返回值及借用句柄限制继续适用。

## 按上下文选择

默认与 unchecked 上下文只考虑普通声明。在 checked 上下文中，对每个声明类型的相应候选组保留 checked 声明，并移除具有匹配 checked 配对的普通声明，再执行既有适用性与重载排序。没有 checked 配对的普通重载仍参与；不能因为存在某个 checked 重载就删除该类型的所有普通重载。返回上下文不改变排序。

例如普通 +(N, byte) 可以比 checked +(N, int) 更适用于 byte 实参。checked 本身不要求每次调用都命中 checked 声明；只有普通版本时，沿普通函数调用执行。一元、复合赋值、前后置更新及可空提升均复用该选择，继续保证目标及操作数单次求值、原有顺序和写回规则。

显式转换使用 cast 自身所在的上下文，而非其操作数内部的上下文。checked((int)unchecked(value)) 可选中 checked 转换，unchecked((int)checked(value)) 使用普通转换。implicit 转换不因 checked 上下文改变候选。转换函数前后的标准数值转换同样遵守 cast 的上下文，窄化可在调用前或调用后进入 panic，仍不串联两个用户转换。

## 函数体、泛型与可空值

声明上的 checked 只影响该声明何时参与选择，不自动把声明体变成 checked 上下文。函数体需要检查时应显式写 checked；否则其普通整数运算仍按默认回绕规则执行。调用方的 checked 不动态进入被调用函数，这与 RFC 0180 的词法上下文一致。

开放泛型体分别保存普通／checked 声明身份和是否提升。具体化后不重选同名函数，即使不同声明替换类型参数后出现相同签名，也不能合并其身份。配对及候选替换按开放声明比较，避免误删仅在具体化后碰巧同签名的普通重载。接口同样保存所选契约；若开放约束只声明普通版本，具体类型另外提供 checked 版本不会覆盖原绑定。

符合既有值类型资格的 checked 声明可以可空提升。输入仍从左到右各求值一次，null 不跳过另一侧副作用；仅在活动负载齐备时调用已选 checked 函数。显式声明可空参数的版本依然由函数体处理 null，不误作提升。可空增减和复合赋值沿原目标／旧值快照写回。

## 所有权、借用与表示

调用严格使用实际选中声明的参数模式。按值拥有输入消费，in 输入借用，拥有结果按普通规则转交。后置旧拥有结果仍须在更新函数执行后可转交；不引入隐式克隆或共享。借用视图／聚合结果继续保护来源，移动后使用、局部来源逃逸及活跃来源替换仍拒绝。

编译器的 FunctionSymbol 保留 checked 身份，普通与 checked 成员具有不同的内部查找名。候选筛选发生在前端；可空形式、更新及借用继续使用现有节点。最终复用普通 HirCall／LirCall，接口约束具体分派到实际实现，没有运行时运算符表、包装对象或新目标 ABI。内建溢出指令仍由 RFC 0180 的显式 checked 算术生成，不根据用户声明的名字推断其函数体不会溢出。

## 边界与验证

该扩展限于用户源码成员，不导入 BCL 泛型数学接口。不开放 checked implicit、不在上表内的 checked 符号、引用返回运算符／转换、显式接口实现、接口默认实现／static virtual 或异常展开。用户函数不强制具有特定溢出策略；需要失败时沿现有显式 checked 内建操作进入退出码70的 panic。完整 C#／BCL 兼容、健全性及总体性能验收仍未完成。

语义参照 dotnet/csharplang 的 C# 11 checked-user-defined-operators 提案已采纳规则；共同程序以仓库固定 Roslyn C#12 实际诊断及执行核对。UserCheckedOperatorTests 另检查独立 HIR 结果／分配释放、LLVM、泛型冻结、直接与约束调用共享实现，以及少量 Dev／Release 原生成功和 panic。[示例](../../examples/user-checked-operators/README.md)可直接运行；实际批次、初次过严的参数模式配对及修正见[进度](../进度.md)。这些功能检查不作为 Rust 性能或内存达标的证明。
