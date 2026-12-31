# RFC 0116：可空 switch 语句与拥有分支控制流

状态：原型。将显式 `T?` 的已有负载模式接入 switch 语句，并保留标签守卫、确定赋值、分支跳转和正常路径清理。

## 选择值与标签

选择值支持现有显式可空类型。标量负载支持 null、有效标量常量、括号、not／and／or、底层同类型、空属性及 var 模式；int／byte／char 可用关系模式，bool 和枚举不可用关系模式。非标量负载支持状态、同类型、空属性及 var 捕获，不扩大到字符串内容或成员属性模式。匹配范围与 and 右侧静态收窄共用 [RFC 0115](0115-nullable-switch-patterns.md) 的绑定规则。

```csharp
static int Classify(int? value)
{
    switch (value)
    {
        case null: return 0;
        case <= 0: return 1;
        case > 0 and var number when number < 10: return number;
        default: return 2;
    }
}
```

选择表达式仅求值一次，先保存值快照，再结束选择表达式的临时拥有者；后续标签及捕获始终使用快照，守卫改写原 Copy 来源不改变待匹配值。标签按源码顺序尝试，default 在全部普通标签失败后执行，与文本位置无关。空 switch 仍求值并清理选择表达式。

与表达式不同，语句允许不穷尽；无匹配且没有 default 时继续执行 switch 后的语句。只有无守卫或可证明恒真的守卫贡献无条件覆盖。可证明覆盖 null 与完整底层有效域时，不增加虚假的无匹配确定赋值路径；开放枚举仍包含未命名的有效底层值。

无 when 的 null 和标量常量标签分别检查重复；null 不与 0、false 或最小整数共用标签身份。已被前序无条件模式覆盖的标签报 SHP3022。非法常量／关系报 SHP3020，负载类型不符及未开放模式报 SHP3029。Roslyn 可能将裸 `case Leaf:` 解析为旧式常量标签，前端仍按类型优先规则识别并检查类型身份及访问权限，不将其登记为常量跳转目标。

## 捕获、守卫与拥有

捕获及守卫命名 out 属于所在分支，共同分支体满足所有可达标签入口的确定赋值。每个标签以选择表达式结束后的赋值事实为起点，不依赖先前失败守卫首次赋值的变量；实际守卫副作用及所有权效果保留。分支裸局部声明仍需要显式大括号，详见 [RFC 0112](0112-switch-label-patterns.md)。

Copy 输入与捕获复制快照。拥有输入在进入 switch 时消费整个可空值，包含空 switch、无捕获标签及最终无匹配路径；原拥有来源不可继续读取。switch 保存唯一拥有快照，未转交的负载在退出 switch 时释放。in 来源不能消费，ref／out 来源在正常返回前须恢复。

拥有捕获在守卫中仅提供只读观察，守卫拒绝时不转移负载。接受后才移动到分支体的实际捕获：`Leaf and var item` 接管 Leaf，`not null and var whole` 接管 Leaf?。不允许重叠拥有捕获，也不允许在守卫中消费、修改或可写借用捕获。只读守卫观察在进入分支体前结束，不能作为已转交拥有者的额外资源根保留。

守卫命名拥有输出沿原分支规则清理：同一分支的失败标签输出保留到该分支退出；全部标签失败时先释放输出，再尝试下一分支。选中分支的 break／continue／return／goto 清理所退出的分支与内层作用域。转交给捕获后的快照不再重复释放；未转交的快照也不能在 break、外层 continue 或 return 中遗漏。

## goto case/default

保留 [RFC 0111](0111-goto-case.md) 的最近 switch 目标规则。可空选择值额外允许 `goto case null;`，只寻找该 switch 中无 when 的 null 常量标签；底层标量常量按负载类型转换后寻找对应标签。括号常量可作目标，类型／范围／逻辑模式与带 when 的标签均不作为直接目标；缺失目标报 SHP3025，非法常量报 SHP3020。

跳转直接进入目标分支体，不重新求值或匹配选择值，不执行目标守卫，也不重新构造拥有快照或捕获。来源分支资源先清理，目标分支局部重新开始为未初始化；不能通过跳转绕过捕获初始化，也不能通过回边重复消费外部拥有值。null 与数值 0、最小整数的目标保持独立。

## 实现与边界

HirSwitchStatement 继续承载语句控制流，HirSwitchLabel 增加可空活动状态／负载范围及捕获元数据。前端复用 BindNullablePattern 与命名类型识别；LIR 语句和表达式复用活动状态／负载范围分派，沿现有 LirVariantTest／Peek／Unwrap 和作用域指令降低。SwitchInputBlock 继续只约束确定赋值，不改变运行时副作用或所有权流。HIR 参考执行器独立管理匹配、拥有快照和分支清理。

不新增运行时模式对象、文本复制、引用计数或 LIR 指令。可空字符串内容、更广递归／属性／列表模式、跨分支共享裸声明和一般 goto 尚未开放。Option／Result 的非消费式 is 查询见 [RFC 0118](0118-variant-is-patterns.md)，消费式 switch 语句见 [RFC 0117](0117-variant-switch-statements.md)。示例见 [可空 switch 语句](../../examples/nullable-switch-statements/README.md)，基础可空语义见 [RFC 0048](0048-nullable-values.md)。

C# 差分只核对共享子集的语义；短验证、HIR 资源事件和原生退出码不代替 Rust 性能、内存或编译速度验收。
