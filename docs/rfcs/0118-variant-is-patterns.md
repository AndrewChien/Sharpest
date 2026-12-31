# RFC 0118：Option／Result is 查询与 Copy 捕获

状态：原型。将内建分支值的状态与直接负载模式用于不消费输入的条件查询。

## 源码与模式

Option<T> 支持 IsSome／IsNone，Result<T,E> 支持 IsOk／IsErr 的 bool 常量属性模式。Value／Error 必须在同一个属性模式中有唯一且匹配的活动状态；属性的书写顺序不影响该检查。跨 and 子模式的状态不能代替当前属性模式的状态声明。

```csharp
static int ErrorOrZero(in Result<Leaf, int> value)
{
    if (value is not { IsErr: true, Error: < 0 and var error }) return 0;
    return -error;
}
```

直接标量负载支持既有常量、关系、逻辑和 Copy 捕获规则。每个活动分支使用自己的完整负载域：例如 Result<bool,int> 的 Error 可匹配整个 int 范围，不能用 bool 域截断。枚举采用底层类型域，枚举关系模式仍拒绝。Option 的有效状态为 None／Some，Result 为 Ok／Err；移动后存储的物理 0 标签不是 Result 的源码状态。

聚合负载支持丢弃、精确同类型测试及 Copy 命名捕获。整个分支值支持 var、精确同类型、空属性和逻辑模式；类型判断没有隐式装箱、数值转换或引用类型层次搜索。只在所有可能负载均 Copy 时允许整个值的命名捕获。拥有输入可以做无捕获查询或显式丢弃，也可复制其 Copy 活动负载；拥有负载及整个非 Copy 分支值的命名捕获给 SHP3029。消费提取继续使用显式 Unwrap／UnwrapErr 或消费式 switch，不建立隐式拥有别名。

最外层 not 可反转带捕获模式的成功／失败边；内部 not／or 中的变量声明仍拒绝。空匹配及全集的最外层否定给不可匹配诊断。Value／Error 不作为普通成员读取接口开放，其语法在本 RFC 中只用于内建模式。

## 求值、借用与确定赋值

输入单次求值，建立短期共享查询借用。先检查活动状态，仅在对应活动分支读取标量范围或复制负载；None 不读取无效负载，非错误状态不解包 Error。匹配成功后写入 Copy 捕获，失败路径保持其未初始化。查询结束即结束借用，原拥有位置继续可用、可替换或按既有权限消费。

Copy 捕获是值快照，后续替换来源或修改捕获不影响另一方。声明空间与条件边确定赋值沿 [RFC 0113](0113-scalar-is-captures.md)，适用于短路、否定、条件表达式、循环、守卫和条件 ref。把可能失败的查询存进普通 bool 不保留捕获初始化的条件关联；整个 Copy 值的无条件 var／同类型捕获可证明不失败。switch 分支中的声明需要显式大括号。

拥有查询临时值在完整条件结束、进入任一语句体之前清理；普通值表达式按外围完整表达式清理。有名拥有者保留至其实际消费或作用域退出。moved、未初始化、冲突借用和不安全临时借用返回仍受原检查，不能以静态必真类型测试绕过输入有效性。

## 实现

可空值及 Option／Result 共用 HirVariantIsPattern；输入、按标签分组的标量范围与捕获分别保存。BindVariantPattern 显式区分查询的 Copy 捕获与消费式 switch 的拥有捕获，显式可空值仍采用自身的模式和收窄规则。

降低复用 LirBorrowStart／End、LirVariantTest／Peek 和既有分支值成员匹配，不增加 LIR 指令、模式堆对象、文本复制、引用计数或运行时借用表。覆盖所有有效状态和负载的查询省去最后一个冗余测试，保留无条件捕获的初始化证明。niche 表示沿既有逻辑标签／负载接口访问。

HIR 参考执行器独立读取活动标签、匹配范围并安装 Copy 快照；借用返回分析扫描查询输入。C# 适配器只核对可共享语法的结果值，资源事件来自 HIR，原生短测核对退出码；这些检查不代替 Rust 性能、内存或编译速度验收。

## 边界与示例

嵌套属性／位置及点分负载路径见 [RFC 0133](0133-property-patterns.md)。列表负载查询及显式新建切片结果的拥有捕获见 [RFC 0134](0134-list-patterns.md)；原拥有负载及借用负载捕获、字符串内容负载和一般运行时类型测试仍待定义。可空查询见 [RFC 0114](0114-nullable-is-patterns.md)，消费式语句见 [RFC 0117](0117-variant-switch-statements.md)，源码示例见 [Option／Result is 查询](../../examples/variant-is-patterns/README.md)。
