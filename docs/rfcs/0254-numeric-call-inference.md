# RFC 0254：泛型调用的数值下界推断

状态：原型。落实根设计 §4.4／7.1 的迁移与静态绑定目标，在 [RFC 0068](0068-user-generic-methods.md)、[RFC 0159](0159-generic-method-overloads.md) 和 [RFC 0192](0192-lambda-generic-inference.md) 的既有调用推断中合并数值实参依据。

## 调用与类型来源

```csharp
static T First<T>(T first, T second) => first;
static T Apply<T>(Func<T, T> f, T value) => f(value);
static T Choose<T>(T value, Func<T> factory) => value;

var number = First(7, 0d);            // double
Func<double, double> next = Math.BitIncrement;
var neighbor = Apply(next, 1);         // double
var fromCallback = Choose(7, () => 0L); // long
```

未写引用传参标记的数值实参直接对应方法类型参数时，收集该类型作为下界，暂不因第一个实参固定类型；包括 in 形参省略 in 标记的调用。范围包含当前 byte／sbyte／short／ushort／char／int／uint／long／ulong／nint／nuint／float／double，不将枚举或 bool 当作数值推断来源。每个泛型候选独立保存依据；显式类型实参继续按给定签名检查转换。

按值元组的叶（含嵌套元组、元组字面量与已有元组值）递归收集下界；T? 形参与已有可空实参形状匹配时，其数值负载也参与合并。条件／switch 实参使用既有自然类型；目标类型 new、集合和未提供的可选参数默认值不凭空提供数值类型。普通、实例、局部及泛型拥有类型的方法共用路径，既有扩展调用仍保留接收者检查。

显式 in／ref／out 实参、委托签名、数组／Span／ReadOnlySpan／List 等容器的元素和用户泛型类型内部，继续按原有精确规则提供依据。省略 in 时数值合并后仍使用已有只读临时值与参数传递机制，不把带转换的值当作原变量地址。不能把元素类型提升当作整个容器转换，也不新增委托变型或适配器。数组到视图及可写到只读视图的已有外层转换继续按 [RFC 0168](0168-span-call-inference.md) 处理，元素仍精确。

## 合并与拒绝

候选类型来自实际收集的下界和精确依据。只有一个候选类型可以通过标准隐式类型转换接纳全部下界、并满足全部精确依据时，才固定对应类型参数。数值类型之间使用已有隐式数值转换表；不依据常量的具体值执行缩窄推断，也不调用用户转换寻找数值共同类型。

| 输入依据 | 结果 |
| --- | --- |
| byte、int | int，与实参顺序无关 |
| uint、long | long |
| float、double | double |
| ulong、double | double，正常允许整数到浮点的精度损失 |
| int 下界、Func<double,double> 中的精确 double | double |
| int?、long? 匹配 T? | T 为 long，结果形状仍为 long? |
| int、uint | 拒绝，不发明第三种 long |
| byte、sbyte | 拒绝，不发明第三种 short 或 int |
| int 下界、ref byte 的精确 byte | 拒绝，即使 int 表达式是可缩窄的常量1 |
| int[]、double[] 匹配 T[] | 拒绝，元素类型不能合并 |

这与二元算术的数值提升不同，也不从调用结果的赋值目标反推类型。完整映射仍须通过类别／接口约束及最终实参转换，约束不负责猜测某种更宽类型。具有相同替换后形参的非泛型重载仍沿原有规则优先，不改变重载排序。

扩展语法的数值接收者不因其他实参更宽而获得新的隐式接收者转换。例如 double 接收者可保持 T 为 double 并接纳 int 实参；int 接收者不能靠另一个 double 实参变成 double 接收者。显式静态调用扩展方法时，其参数按普通按值调用推断。

## 回调依赖与固定顺序

按值数值下界与 [RFC 0192](0192-lambda-generic-inference.md)／[RFC 0193](0193-method-group-output-inference.md) 已有回调输出合并。没有输入依赖的 lambda 或方法组输出可以同轮贡献依据，例如 int 值和返回 long 的无参 lambda 选择 long。方法组在最终转换时仍须满足精确委托签名，不生成数值返回适配。

输出依赖尚未确定的回调输入时，延后固定该输出参数。例如 `Create<T,U>(T fallback, Func<U,T> make, Func<U> factory)` 的 factory 先确定 U，make 才能提供 T 的自然结果；不能先根据 fallback 的 int 下界把 T 固定为 int，再错误拒绝返回 double 的 make。无独立可固定变量时，已有依据可以打破依赖环；只有无来源的 Func<T,T> 闭环仍不推断任意 T。

每轮固定已具备依据的类型或排除不合法候选，直到不再前进。已有精确类型先校验全部数值下界，不把最终常量缩窄误当作合法的下界合并；获得完整映射后继续检查约束。共同 lambda 输入、单次体绑定、开放泛型已选声明、所有权及借用来源规则保持。

## 表示、验证与范围

这是前端静态绑定扩展，不新增 HIR／LIR 操作、运行时类型判断、装箱、泛型字典或委托包装。生成现有数值转换和具体类型的直接调用；选择 double 时按 double ABI 与布局生成，不能保留 int 运算后假装结果是 double。编译期候选收集本身有实际成本，不宣称已经完成编译速度优化。

短验证以固定 Roslyn C#12 的实际编译／执行检查共同值、推断结果类型和非法调用；重载探针区分实际类型，资源计数覆盖拥有元组及数组。一个 Release 原生程序检查精确结果类型、乱序具名单次求值、已有委托与数值实参、回调依赖。只复核直接受影响的既有泛型、回调及视图用例，不由本 RFC 要求长性能校准或全量历史回放。

完整引用类型公共类型推断、委托变型、跨目标任意 lambda 体推断、条件／switch 内部回调的联合反推、更多泛型能力仍按各自契约推进。例子见 [generic-numeric-inference](../../examples/generic-numeric-inference/README.md)，具体执行及失败修正在[进度](../进度.md)记录。Rust 仍是运行性能、内存及代码质量主对照，.NET 只用于共同语义；本功能不构成整体性能、内存、编译速度或相对 GC 速度达标结论。
