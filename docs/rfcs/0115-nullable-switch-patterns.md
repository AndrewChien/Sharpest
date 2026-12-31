# RFC 0115：可空 switch 表达式的负载范围与静态收窄

状态：原型。扩展显式 `T?` 的 switch 表达式，复用可空 is 模式的绑定和已有消费式匹配降低。

## 源码范围

可空 int／byte／char／bool／枚举的 switch 表达式支持 null、标量常量、括号、not／and／or、底层同类型及空属性模式，并保留捕获、丢弃和 when 守卫。int／byte／char 可用关系模式；枚举保留开放底层值域，仍不支持关系模式。

```csharp
static int Classify(int? value) => value switch
{
    null => 0,
    <= 0 => 1,
    > 0 and var number when number < 10 => number,
    _ => 2
};
```

输入只求值一次，匹配与捕获使用初始快照。null 与非空负载分别参与覆盖，常量或关系模式只匹配非空负载；`not >0` 同时包含空状态及非正负载。匹配成功后才执行守卫，失败继续尝试后续分支，只有选中分支求结果。

and 右侧使用左侧的静态收窄类型，与 [RFC 0114](0114-nullable-is-patterns.md) 相同。`>0 and var number` 绑定底层 int；`not null and var whole` 的 whole 仍为 int?。两个 or 子模式收窄到同一底层类型时保留该类型，包含 null 的组合保持 T?；not 不收窄输入。捕获可见于本分支的守卫及结果，分支之间可重名，内部 not／or 中的变量声明仍拒绝。

用户类型名在逻辑模式中可能被解析为 ConstantPatternSyntax。绑定时按当前类型／导入环境区分能解析的类型名与常量，类型存在时优先使用类型身份并检查访问权限；枚举类型与 class 类型均可用于同类型测试。不能仅凭解析节点名称把 `Leaf and var item` 当成无效常量。

## 拥有与 Copy 捕获

is 与 switch 共用匹配范围和收窄规则，但保持各自的消费契约。Copy 输入及捕获保存值快照；拥有 switch 输入沿既有语义消费整个可空值，不能在匹配后继续读取原拥有来源。

拥有捕获在守卫中仅提供只读观察，失败不移动活动负载，后续分支可再次观察或接管；接受后才移动给结果。`Leaf and var item` 把非空 Leaf 交给 item；`not null and var whole` 则交付整个 Leaf?。不允许同一分支建立多个重叠拥有捕获，不能在守卫中消费、修改或可写借用捕获，不能绕过 in／ref／out 的权限与正常恢复要求。

守卫内的命名拥有输出在分支失败时清理，随后才进入下一分支；表达式临时仍沿外围完整表达式结束。拥有结果仅由选中分支构造和转交，不增加文本克隆、隐式引用计数或模式分配。

## 覆盖与诊断

switch 表达式必须覆盖空状态与底层类型的完整有效域，只有无守卫或可证明恒真的守卫贡献覆盖。缺失报 SHP3021，不可达或自身无匹配值报 SHP3022。即使某个 C# 编译器对仅缺 null 的表达式省略告警，Sharpest 仍要求显式覆盖；这是既有全域穷尽契约，不根据当前常量输入省略类型域。

标量常量／关系错误继续报 SHP3020，可空负载类型和未开放模式报 SHP3029；声明空间与跨分支读取使用已有 SHP1003／SHP1002。拥有捕获重复、守卫权限、移动与借用来源继续使用既有诊断，不能只因新增范围模式就跳过所有权检查。

## 实现与边界

BindNullablePattern 为 is 与 switch 共用活动标签、范围集合、捕获类型及静态收窄逻辑；调用方明确是否允许消费式拥有捕获。switch 为拥有捕获建立既有的只读守卫变量，沿用 HirVariantSwitch、LirVariantTest／Peek／Unwrap、原有状态分派与清理。不新增 HIR／LIR 指令或运行时对象，HIR 参考执行和 LLVM 降低仍分别实现执行逻辑。

可空 switch 语句按 [RFC 0116](0116-nullable-switch-statements.md) 接入相同负载模式，另行管理不穷尽出口和分支跳转。可空字符串内容模式、更广的属性／递归／列表模式、跨底层类型转换与完整 C#／BCL 兼容仍未完成。Option／Result 的已有属性模式保持原契约。示例见 [可空 switch 模式](../../examples/nullable-switch-patterns/README.md)，基础可空语义见 [RFC 0048](0048-nullable-values.md)。

C# 仅用于共享子集的语义差分；短测、HIR 资源事件和原生退出值不替代 Rust 性能、内存或编译速度验收。
