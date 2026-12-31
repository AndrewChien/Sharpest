# RFC 0184：可空值的 GetValueOrDefault

状态：原型。扩展 [RFC 0048](0048-nullable-values.md) 的显式可空值成员，在已有默认值、隐式转换与所有权规则内提供普通 C# 调用拼写。

## 类型、重载与默认值

接收者须为显式 T?，T 为受支持的标量、枚举、非 ref-like 值结构／记录／元组，或带 struct／unmanaged 约束的类型参数。结果类型始终为 T。

| 调用 | 空接收者的结果 | 绑定要求 |
| --- | --- | --- |
| value.GetValueOrDefault() | default(T) | T 必须具有可证明有效的默认状态 |
| value.GetValueOrDefault(fallback) | 求值并转换后的 fallback | fallback 可隐式转换到 T |
| value.GetValueOrDefault(defaultValue: fallback) | 同上 | 参数名精确为 defaultValue |

非空接收者返回活动负载。零实参使用逻辑默认值，不调用 T 的显式无参构造函数。例如 int 得到 0，即使一个普通 struct 声明了无参构造函数，默认字段仍按 default(T) 初始化。

Copy 资格不代替默认值有效性检查。包含非空拥有字段的结构体可能没有合法默认值，此时零实参调用报告 SHP3005，仍可使用带有效 fallback 的重载。开放泛型 where T:struct 不保证任意 T 都有合法默认值，因此只支持显式 fallback；where T:unmanaged 可使用零实参形式。

显式 fallback 复用已有上下文绑定及隐式转换，包含范围内数值常量、元组、用户转换和静态抽象接口转换；不增加隐式窄化。泛型体继续使用定义时已选的转换声明。错误数量／名称、ref／in／out 实参和显式方法类型实参均拒绝。

## 求值顺序与接收者位置

这是普通方法调用，显式 fallback **始终求值**，包括接收者非空时的调用及其转换。与仅在空分支求右侧的 [??](0183-coalesce-conversions.md) 不同，GetValueOrDefault 不能用惰性合并直接替代。

1. 求接收者的位置或临时结果一次，并要求接收者已经初始化。
2. 求显式 fallback 并完成到 T 的转换，保存独立结果。
3. 读取接收者当前位置的值，根据状态选择负载或已保存的 fallback。

```csharp
static int Change(ref int? value)
{
    value = 7;
    return 0;
}

int? value = 0;
int result = value.GetValueOrDefault(Change(ref value)); // 7
```

接收者变量的位置先确定，读取发生在实参求值后，所以实参通过合法 ref 别名改变它时，方法读取改变后的状态和值。数组索引、字段路径、引用返回或接收者函数不会重新执行。按值 getter／函数接收者先产生独立临时结果，之后覆盖原来源不会改写该临时结果。

`int? value; value.GetValueOrDefault(Set(out value))` 仍因接收者未初始化而拒绝，不能借实参的 out 初始化补足先前读取要求。条件访问的外层空接收者会跳过整条调用及 fallback，见 [RFC 0121](0121-conditional-access.md)。

## 所有权、地址与清理

Copy 接收者被读取但不消费。拥有型 T? 按值消费，活动负载只转交一次；空分支转交 fallback。fallback 即使未选中也已求值，未转交的拥有资源在完整表达式的既有清理范围内释放，丢弃整个方法结果同样清理。没有隐式克隆或引用计数。

消费 in／只读拥有来源、消费后重读、未恢复的 ref／out 输入及从容器移出拥有元素继续拒绝。保存字段或元素地址期间，实参不能替换底层拥有者、释放集合或使 List 增长搬迁。

已有引用返回保留其来源借用。例如 Slot(ref value).GetValueOrDefault(Change(ref value)) 不能经原变量绕过活跃引用修改来源，报告 OWN2002。需要修改时可先取得 `ref int? current = ref Slot(ref value)`，再经同一合法别名调用 `current.GetValueOrDefault(Change(ref current))`。这是所有权迁移边界，不因 C# 允许引用别名而放宽。

## 实现与范围

前端以 HirNullableDefault 保存接收者及已绑定的 fallback；LIR 先检查初始化并保护必要地址，保存 fallback 后才加载接收者，复用已有标签测试、活动负载提取、分支及 drop。解释器独立按相同顺序读取真实位置。LLVM 指令、布局和目标 ABI 不新增协议，不引入装箱、成员动态分派或堆包装。

显式可空 class、string、数组或其他引用形态负载不因此获得该内建成员；其合法用户／扩展方法仍按原规则解析。Option／Result、Nullable<T> 拼写、方法组形式和完整 BCL Nullable 成员不在本 RFC 范围。

共同语义用仓库固定 Roslyn C#12 的实际编译／执行核对；所有权、默认有效性及地址保护由 Sharpest 诊断检查，另检查 HIR 资源计数、LLVM 生成与少量 Dev／Release 原生执行。示例见[可空默认值](../../examples/nullable-defaults/README.md)，实际批次、失败修正与范围见[进度](../进度.md)。这些是功能检查，不构成 Rust 性能／内存、相对 GC 性能或编译速度验收。
