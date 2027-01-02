# RFC 0126：foreach 元组声明解构

状态：原型。接续 [RFC 0124](0124-tuples-and-declaration-deconstruction.md) 的元组与声明解构，以及 [RFC 0019](0019-consuming-iteration.md)／[RFC 0021](0021-borrowed-iteration.md) 的消费与借用遍历。

## 语法与来源

```csharp
foreach (var (left, right) in items) sum += left + right;
foreach ((int left, int right) in items) sum += left + right;
foreach ((var left, int right) in items) sum += left + right;
foreach (var ((left, right), tag) in nested) sum += left + right;
foreach (var (_, tag) in owned.IntoIter()) sum += tag;
```

来源沿用数组、List、Span／ReadOnlySpan 和显式 OwnedIterator。内建元组按匹配的项数及嵌套结构展开，支持长元组和丢弃；用户、Copy记录及扩展Deconstruct的foreach由[RFC 0129](0129-deconstruct-foreach.md)接通。头部叶目标须是新变量声明或丢弃，不能给已有变量赋值。源表达式在声明这些变量之前绑定，运行时只求值一次。

`var (_, tag)` 中的 `_` 是声明丢弃，外围同名局部不受影响。表达式形式的裸 `_` 仅在没有同名局部、隐式字段或常量时作为丢弃；存在同名目标时拒绝，不能借此向已有变量赋值。

## 值、借用与所有权

普通遍历保留容器所有权。每个 Copy 叶取得独立值，允许已有的隐式数值提升等转换；拥有叶取得原元素字段的 `in` 只读借用，不复制或移出资源。即使元组整体拥有资源，其中的 Copy 子元组仍可独立复制。拥有叶的显式类型继续要求精确匹配，包含当前元组名称描述限制。

全部用户绑定沿用 foreach 的只读位置规则：不能重赋值、增减或取可写 ref。普通遍历的拥有叶还受只读借用保护，不能修改可达 class 负载、按值消费或从循环逃逸。最后使用之前，来源不能被替换、转交或执行会使元素地址失效的操作；现有借用分析继续决定权限恢复时机。

显式 `IntoIter()` 消费来源，并把当前元素的拥有叶各转交一次。新绑定位置仍只读，但 class 负载可修改，拥有叶可消费或按现有规则返回；已移动叶不能再次使用。in 消费限制与 ref 参数正常返回前恢复要求不变。不能把普通遍历静默变成消费遍历。

## 丢弃、作用域与清理

消费拥有元组时，编译器先在循环体外层声明用户绑定，再在内部头部作用域保存当前元组并转交选定字段。头部作用域结束时立即清理未转交的拥有字段，包括嵌套丢弃项，先于执行用户循环体。因此丢弃资源不与体内新分配无故重叠。

普通借用遍历不释放丢弃字段，它们继续由原容器拥有。临时拥有来源沿用 RFC 0021 的循环寿命延长规则，循环退出后清理；已有容器不因丢弃而丢失字段。

用户绑定每轮重新初始化，作用域覆盖循环体。相邻循环可复用名称；外围重名、嵌套重名和循环外访问继续诊断。正常结束、continue、break 和 return 沿用既有循环清理，消费遍历最终清理未消费后缀并释放缓冲区；返回的拥有叶转交调用方。

## 实现与边界

前端把模式展开为编译器私有迭代变量、字段投影与循环体前置声明；消费拥有元素额外使用内部快照作用域。普通和解构 foreach 共用来源及借用模式选择。复用 HirForEach、现有声明／赋值／借用、LIR、HIR 解释器和清理路径，不新增迭代运行时、元组堆包装或分配辅助函数。

本文的直接字段拥有叶维持原借用／消费规则；方法Deconstruct的out输出则独立拥有，混合模式的权限与循环体前清理见RFC 0129。同步用户枚举来源按[RFC 0307](0307-pattern-foreach.md)接入相同头部绑定；当前不支持 await／ref 解构 foreach 及已有目标头部。元组显式 in／ref／out 及容器之间的直接转换仍要求相同元素类型与名称描述；本 RFC 不放宽这些限制，也不实现完整 C# 枚举协议；独立声明／赋值的 Deconstruct 语法另见 [RFC 0128](0128-deconstruct-patterns.md)，元组相等／不等比较另见 [RFC 0127](0127-tuple-equality.md)。

验证使用共享 C# 值结果、独立 HIR 资源计数／事件、安全反例和少量 dev／release 原生退出码。C# 仅用于共享语义对照；这些检查不测量原生内存峰值，也不构成 Rust 性能、内存或生成代码质量验收。

示例见 [foreach 元组解构](../../examples/tuple-foreach/README.md)，实际验证范围及失败修正记录见[进度](../进度.md)。
