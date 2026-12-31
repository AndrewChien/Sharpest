# RFC 0117：Option／Result 的 switch 语句

状态：原型。将已有状态／负载模式接入 switch 语句，复用分支值的消费、只读守卫与控制流清理。

## 源码与模式

选择值支持内建 Option<T> 与 Result<T,E>。模式沿用 [RFC 0028](0028-variant-payload-patterns.md)：Option 使用 IsSome／IsNone，Result 使用 IsOk／IsErr，状态属性只接受 bool 编译期常量。Value 与 Some／Ok 对应，Error 与 Err 对应；负载必须在同一个属性模式中声明唯一、相符的活动状态，属性书写顺序不限。

```csharp
static int Read(Result<Leaf, int> value)
{
    switch (value)
    {
        case { IsOk: true, Value: var leaf } when leaf.Value < 0: return 0;
        case { IsOk: true, Value: var leaf }: return leaf.Value;
        case { IsErr: true, Error: < 0 and var error }: return -error;
        case { IsErr: true }: return 0;
    }
}
```

标量负载复用有效常量、括号、逻辑组合、同类型及 var 捕获；int／byte／char 支持关系模式，bool 和枚举不支持关系模式。聚合负载支持丢弃和精确同类型测试／捕获。可匹配整个分支值的同类型、var、空属性及 not／and／or 组合，not／or 内不能声明变量。裸命名类型可能被解析为常量模式，绑定时按当前类型／导入环境识别类型，检查精确身份和枚举访问权限；这也作用于表达式的同类负载模式。

只识别内建纯状态与负载，不调用用户 getter，不对未激活负载求值。嵌套属性、位置、列表和解构模式未开放；需要嵌套匹配时先捕获负载，再写一个 switch 语句或表达式。

## 顺序与完整域

选择值求值一次，保存快照，结束选择表达式临时资源后开始分派。模式成功后才执行 when，失败继续尝试后续标签，副作用保留；Copy 来源即使被守卫修改，后续模式和捕获仍使用原快照。default 在普通标签全部失败后执行，与文本位置无关。

语句允许不穷尽；没有匹配和 default 时继续后续语句。只有无守卫或可证明恒真的守卫贡献无条件覆盖。Option 按 None／Some，Result 按 Ok／Err 各自完整负载域检查覆盖与不可达。成功、错误负载类型和范围可以不同，不能用 T 的范围替代 E 的范围，也不将 Result 移出槽的物理 0 标签视为源码可读分支。可证明穷尽时不添加虚假的无匹配确定赋值路径。

模式错误、不可达和拥有冲突继续使用 SHP3020／SHP3022／SHP3023。C# 测试适配器的普通属性不能向 C# 流分析器声明互补状态关系，因此不能以该适配器缺少穷尽证明为由放松 Sharpest 的完整域分析；参考执行可补防御性出口，Sharpest 始终检查原始源码。

## 捕获、守卫与资源

分支捕获、命名 out、共同入口确定赋值和声明作用域沿用 [RFC 0112](0112-switch-label-patterns.md)。标签赋值事实从选择表达式结束后开始；实际失败守卫的副作用、移动与借用不会回滚。

Copy 选择值与捕获复制快照。拥有选择值在进入 switch 时整体消费，即使 switch 为空、无捕获或无匹配也不恢复原来源。守卫中的拥有捕获只读，失败后仍由唯一快照负责负载，接受后才移动给实际分支捕获。整个分支值和它的拥有负载不能同时建立重叠拥有者；拥有捕获不能在守卫中消费、修改或可写借用。真正接管后的分支体可以按既有权限修改、消费或返回负载。

只读守卫观察在进入分支体前结束。捕获与守卫输出按分支作用域清理，未转交快照在退出 switch 时释放，且只释放活动负载。break、外层 continue、return、goto 及循环重入遵循已有作用域指令，不重复释放已转交负载，也不遗漏未捕获的拥有值。in 不能消费拥有分支值，ref／out 正常返回仍须恢复；拥有数组元素不能直接移出，借用返回不能指向本次匹配的局部拥有捕获。

## 分支跳转与实现

可使用 goto default 直接进入本 switch 的显式 default 体，跳过匹配、捕获和守卫。来源分支先清理，目标局部重新开始为未初始化；共同 default／模式分支不能依赖被跳过的捕获初始化。Option／Result 没有可作 case 目标的编译期分支值常量，goto case null 或底层数值均报 SHP3020，不能把它们解释成某个负载或状态。嵌套标量／可空 switch 仍按最近目标表工作，详见 [RFC 0111](0111-goto-case.md) 与 [0116](0116-nullable-switch-statements.md)。

表达式与语句共用 BindVariantPattern 和各活动分支的 VariantPatternDomain；显式可空值继续路由到自己的模式规则。沿现有 HirSwitchStatement、标签元数据、LirVariantTest／Peek／Unwrap 和作用域清理降低；HIR 参考执行器独立执行。没有新增 HIR／LIR 节点、后端指令、运行时对象、文本复制或引用计数。

Option／Result 的非消费式 is 查询与 Copy 捕获见 [RFC 0118](0118-variant-is-patterns.md)。更广递归／属性／列表模式、借用负载捕获、跨分支共享裸声明和一般 goto 仍未开放。示例见 [Option／Result switch 语句](../../examples/variant-switch-statements/README.md)。C# 仅作适配器子集的语义对照，短验证和原生退出码不代替 Rust 性能、内存或编译速度验收。
