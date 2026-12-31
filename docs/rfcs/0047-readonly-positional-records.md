# RFC 0047：Copy 只读位置记录

状态：原型。以固定 TinyCsvParser 的 `CsvFieldRange` 为需求，接通 C# 形式的 `readonly record struct`，沿用现有值布局、所有权检查与原生编译链。

## 声明与布局

```csharp
public readonly record struct CsvFieldRange(int Start, int Length, bool IsQuoted, bool NeedsUnescape);
```

仅接受只读值记录；每个位置参数生成同名 public init 属性。本 RFC 定义 Copy 成员的规则。标量、枚举、嵌套 Copy struct/记录，以及 Copy Option/Result 可作为成员。拥有成员、只读属性借用及显式 ToString 的扩展见 [RFC 0050](0050-owning-records.md)；本 RFC 的复制、with 和解构规则仍仅适用于 Copy 记录。Span/ReadOnlySpan 成员继续按现有借用存储规则拒绝。

实例以内联字段按声明顺序布局，不增加对象头、装箱、引用计数、堆分配或运行时记录元数据。`CsvFieldRange` 的大小/对齐为 12/4 B，字段偏移为 0/4/8/9。空记录沿用现有空 struct 的 1 B 表示；这不保证所有记录都与 Rust 默认布局相同。

类型可声明当前支持的普通方法与直接嵌套枚举。实例方法隐含只读 `in this`；static 方法沿用原有规则。位置属性、源方法、嵌套枚举及合成成员共享声明空间，重名拒绝。

## 构造与属性

支持显式/目标类型 `new`、完整位置参数和命名参数；命名参数依源码顺序求值。按位置命名后可继续位置参数，乱序命名后不可再跟位置参数。参数数量、名称、重复与类型逐项检查。

支持对象初始化器，包括构造之后覆盖位置属性；构造实参先求值，再按源码顺序求值初始化项。同一初始化器中的重复属性拒绝。无参数构造对剩余属性产生逻辑默认值；若某属性类型没有有效默认值（例如 Result），必须用完整位置构造或初始化器提供它，`default` 也按现有类型规则检查。

属性读取产生 Copy 值快照，不能获取属性存储地址。属性本身或其内嵌 struct 字段不可在普通赋值、增减、复合赋值、ref 局部/返回或显式 in/ref/out 中作为目标。省略 `in` 的只读实参可借用求值所得临时副本；后续实参修改来源时，已求值的属性值保持不变。

## with

```csharp
CsvFieldRange next = original with { Start = 7, NeedsUnescape = true };
```

来源只求值一次，并先保存完整记录值，再按源码顺序求值更新项。随后用指定的新值和来源快照中未指定的属性构造结果；更新表达式即使修改原变量，也不能影响已保存的来源。空初始化器合法；嵌套 `with` 仍按相同顺序执行。重复/未知属性、类型错误与不可支持的初始化形式拒绝。

当前 `with` 仅适用于此 RFC 的只读记录；普通 struct 的 `with` 尚未开放。

## 合成操作

| 操作 | 契约 |
| --- | --- |
| 同记录类型 `==` / `!=` | 两个操作数按值求值，按成员递归比较 |
| `Equals(R other)` | 只读接收者，等价的结构相等 |
| `GetHashCode()` | 只读接收者，相等值得到相同哈希 |
| `Deconstruct(out ...)` | 非空位置记录按声明顺序写出每个属性 |

比较普通 Copy struct 的全部内嵌字段；Option/Result 先比较标签，只访问活动负载，不能读取 None 或另一分支的无效数据。空记录相等且哈希为零。

哈希按字段顺序使用 unchecked `h * -1521134295 + componentHash`；首字段直接作为初值。int/枚举采用整数值，byte 零扩展，bool 为 0/1，char 为 `c | (c << 16)`。嵌套值递归组合，Option None 为 0，Some/Ok 为标签 1 与活动负载组合，Err 为标签 2 与活动负载组合。记录只包含当前标量/枚举/其他记录时，测试对照本机 C# 编译结果；普通 struct 与自定义 Option/Result 的哈希数值不承诺匹配 .NET ValueType 或适配器。哈希不能作为跨版本持久化格式。

解构使用显式 `.Deconstruct(out x, out y, ...)` 调用；元组声明/赋值语法尚未开放。`out` 仍服从既有独占借用规则：C# 接受的 `.Deconstruct(out x, out x)` 在 Sharpest 拒绝并报告 OWN2002。普通记录值整体仍可通过 in/ref/out 传递、整体替换，并放入字段、数组、Span、List 或 Option/Result。

## 当前限制

可写 record struct、record class、泛型记录、参数修饰符/属性、类型属性、继承/接口、显式字段/实例属性/构造/运算符、合成相等／哈希入口的精确替换暂不支持；显式完整位置解构见 [RFC 0165](0165-explicit-record-deconstruct.md)；位置默认参数与静态 getter 见 [RFC 0051](0051-static-getters-record-defaults.md)；精确形式的 public override string ToString() 见 RFC 0050。相等／哈希入口的精确形状及不符合 RFC 0050 override 形式的无参 `ToString` 继续保留；不同签名的普通／泛型方法重载及其与合成入口的共存见 [RFC 0164](0164-record-method-overloads.md)；当前不自动生成 ToString/PrintMembers，不支持隐式记录格式化、object 相等、装箱、反射或接口转换。通过属性返回的普通 struct 调用可写实例方法仍受现有可写接收者位置规则限制，不自动生成 C# 防御性副本。

实现复用现有 HIR/LIR：属性读取使用保持聚合值的 identity 快照；构造和 `with` 使用内联值构造与合成 helper；相等、哈希、解构展开为已有表达式与调用。没有新增 CLR 依赖。合成代码的构建成本尚未做大型项目验收，不能把语法接通或小函数优化结果作为编译速度结论。

## 实际迁移与验收边界

CSV 探针恢复原始 `CsvFieldRange` 声明及三处位置构造。原始 private `ParseState` 同样保留；static 叶函数、显式 `in CsvOptions`、精简选项以及错误码/位置的适配仍存在。整个 TinyCsvParser 的泛型映射、外层读取器、错误对象与公开 API 尚未迁移。

正确性用本机 Roslyn C#、独立 HIR 和 native O0/O2 对照。性能/内存的主对照仍为 Rust；需保持任务语义、有效输入及可见结果一致，并读取实际 DLL 的代码。布局、无物理分配或短指令序列仅是局部证据，运行时间、实际存活内存、完整部署体积和构建成本仍需各自测量。
