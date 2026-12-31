# RFC 0122：可空标量提升运算

状态：原型。为现有标量运算提供显式 `T?` 提升，保持 Copy 快照、正常路径资源清理和原有可空布局。

## 适用类型与结果

至少一侧为显式可空标量时，先按现有规则为底层负载绑定运算，再决定可空结果。当前负载为 int、byte、char、bool 和现有 int／byte 底层枚举。普通 struct、记录、拥有类型、Option／Result 和不透明泛型参数不因本功能获得标量运算能力。

| 运算 | 负载条件 | 结果与空状态 |
| --- | --- | --- |
| 一元 `+ - ~` | 适用的整数；枚举仅 `~` | 负载结果 R 提升为 R?；空输入得到 null |
| 一元 `!` | bool | bool?；空输入得到 null |
| `+ - * / % << >> >>> & \| ^` | 原有标量运算合法 | 负载结果 R 提升为 R?；任一侧为空时通常得到 null |
| `== !=` | 原有标量相等合法 | 非空 bool；两侧空相等，仅一侧空不相等，均有值时比较负载 |
| `< <= > >=` | 原有标量关系运算合法 | 非空 bool；任一侧空时为 false，均有值时比较负载 |
| bool? 的 `&` | bool／bool? 组合 | 任一侧为 false 得到 false；均为 true 得到 true；其余得到 null |
| bool? 的 `\|` | bool／bool? 组合 | 任一侧为 true 得到 true；均为 false 得到 false；其余得到 null |
| bool? 的 `^` | bool／bool? 组合 | 均有值时按 bool 异或，否则 null |

byte／char 的普通算术及移位结果提升为 int?，不会偷偷窄化回原类型。>>> 沿 [RFC 0182](0182-unsigned-right-shift.md) 先提升、再按低 5 位计数执行逻辑右移。枚举沿用原有零常量转换、允许的底层整数加减、同枚举位运算、减法和比较；不引入不同枚举之间的隐式运算。运算结果由运算符和操作数决定，赋值上下文不能把 int? 自动窄化为 byte?。

一侧为非空标量、另一侧为可空标量时，按同样规则处理。算术／关系／位运算中的无类型 null 从另一侧标量推导可空类型，例如 `x + null`、`null < x` 和 `false & null`；两侧均无类型的算术没有负载类型，给出诊断。已有 `value == null`／`!= null` 保持状态查询与非空拥有值限制；纯 `null == null`／`!= null` 可静态得到 bool。

```csharp
byte? count = 3;
char? delta = (char)4;
int? total = count + delta;
bool less = total < 9;
bool? unknown = null;
bool? disabled = unknown & false; // false
bool? enabled = unknown | true;   // true
```

## 求值、快照与安全

除一元运算外，两侧从左到右各求值一次，求值发生在空状态检查之前。左侧的 null 不跳过右侧调用、out 初始化、拥有实参转交或临时资源构造；`bool?` 的 `&`／`|` 也始终求值两侧。`&&`／`||` 不接受 bool?，不得被误实现为三值短路逻辑。

每个操作数保存独立 Copy 快照。右侧重新赋值原左侧变量，不改变已经取得的左侧值。读取未初始化变量、借用冲突、ref/out 正常返回恢复和临时拥有者清理继续由现有分析负责。

活动负载仅在状态已匹配的分支读取。任一侧空时，除前述布尔三值规则外，不执行底层算术；例如 `nullInt / zeroInt` 产生 null，不触发除零。两侧均有值时，除零、溢出和移位计数沿用既有标量运行规则；内建 checked 算术与窄化的后续支持见 [RFC 0180](0180-checked-arithmetic.md)，不引入异常展开语义。

HIR 的 HirLiftedOperation 只保存编译器生成的 Copy 操作数快照及结果表达式。结果使用现有状态测试、条件表达式、解包和标量运算；LIR／LLVM 复用既有指令与控制流。HIR 解释器独立保存快照并执行结果表达式。没有新的目标 ABI、堆包装对象、GC 或引用计数。

## 当前边界与验证

可空复合赋值与前后置增减按 [RFC 0123](0123-nullable-scalar-updates.md) 保存原目标和旧值、执行右侧并按目标类型写回，保留地址有效性、必要的窄化和结果快照。本 RFC 不开放一般可空跨负载数值转换、拥有／记录相等、用户运算符、Nullable<T> 拼写或原变量的流类型细化。值类型负载的 GetValueOrDefault 另按 [RFC 0184](0184-nullable-get-value-or-default.md) 提供合法默认值或始终求值的显式默认实参，接收者位置读取与双侧算术快照规则不同。

正确性通过 C# 共享值差分、HIR 资源计数与非法程序诊断，以及小规模 dev／release 原生程序验证。C# 仅用于共享语义参考，Rust 仍是运行性能、内存与生成代码质量的主要验收对象。当前验证不作 Rust 性能、内存或编译速度达标结论，具体范围见[进度](../进度.md)。

示例见[可空标量运算](../../examples/lifted-operators/README.md)，布局与基础语义见 [RFC 0048](0048-nullable-values.md)，条件访问见 [RFC 0121](0121-conditional-access.md)。
