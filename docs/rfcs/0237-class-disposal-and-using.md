# RFC 0237：class 资源释放钩子与 using

状态：原型。落实根设计第 6.7 节的首个用户资源清理契约，复用现有唯一所有权、字段清理、临时值和正常控制流退出机制。当前开放唯一拥有 class；带释放钩子的 struct 仍需独立初始化／移动状态设计，暂以 SHP3070 拒绝。

## 原生接口与身份

当源码引用 `IDisposable` 且本次输入未声明 `System.IDisposable` 时，编译器提供自己的 `System.IDisposable` 接口：

```csharp
namespace System
{
    public interface IDisposable
    {
        void Dispose();
    }
}
```

class 直接或间接实现该原生接口，并提供现有规则下匹配的 public 实例 `void Dispose()`，即可获得释放钩子。泛型 class、接口继承和 `where T : IDisposable` 沿已有静态分派实现。没有隐式装箱、CLR 依赖、接口对象头或运行时泛型字典；原生接口不成为动态接口值。

钩子由实际接口身份决定。普通同名 `Dispose` 方法、其他命名空间的同名接口和源码遮蔽的 `System.IDisposable` 保持普通用户声明语义，不会仅因拼写触发自动清理。消费式钩子不能同时实现另一个没有继承原生 IDisposable 的普通同名接口方法，以免开放模板把消费调用误当成普通借用。

## 自动与显式释放

```csharp
Resource first = new();
Resource second = first;
second.Dispose();
```

正常离开作用域、提前返回、break／continue、覆盖旧拥有值、丢弃完整表达式临时值，以及数组／List／可空值的递归清理，都沿统一 drop 执行。对于完整有效的资源对象，先调用自身钩子，再按字段声明顺序递归清理仍拥有的字段，最后释放对象存储。局部拥有者按声明逆序处理；数组和 List 有效元素沿既有顺序清理。

显式 `value.Dispose()` 复用同一 drop，消费实际接收者一次；随后访问或重复调用由现有所有权分析拒绝。已移动、未初始化或空的句柄跳过钩子，不因外围作用域结束重复清理。临时资源可以立即 Dispose；非资源类型的普通同名方法继续沿普通实例调用。

原生 Dispose 是资源消费契约，与 .NET 中普通可重复实例方法有差异。钩子不能消费整个 this，也不能移出带钩子对象的拥有字段后让对象处于部分失效状态；本轮保守拒绝直接或间接按值移出此类字段。可借用字段，或经正常返回前恢复有效值的 ref 函数替换。数组／视图拥有元素禁止移出的规则保持。直接条件释放 `resource?.Dispose()` 的后续扩展见 [RFC 0238](0238-conditional-disposal.md)：消费整个原始拥有值，空值跳过钩子，不授予移出借用投影的权限。

钩子可以读写允许访问的 Copy 状态、借用其字段并调用现有函数。拥有字段仍由编译器清理，不能手工再消费一份。需要失败返回的提交／刷新应作为普通 Result 方法；panic 为进程终止，不承诺执行用户钩子或回滚。解释器出现 panic 后不继续运行用户清理代码，保留原始失败；这不提供异常展开语义。

## using 边界

```csharp
using Resource first = new(), second = new();
using (Resource nested = new())
{
    nested.Touch();
}
```

`using var`／显式类型的 using 声明需要初始化值，边界为所在显式块；[RFC 0306](0306-top-level-statements.md)的顶层using声明以隐式入口为边界；同一声明可依现有规则声明多个资源。`using (T value = expression) statement` 形成独立作用域，声明资源后执行主体，正常退出时清理。`using (expression)` 将表达式移动到不可见的私有拥有者，在主体退出时清理；如果表达式是已有拥有局部，原局部立即失效。

using 使用统一 drop，不插入另一次普通 Dispose 调用。绑定不能重新赋值，也不能取其可写 ref、传给显式 ref/out 或 ref 扩展方法来替换句柄；对象负载仍按现有权限可写。显式 Dispose、按值移动和返回资源都沿 Sharpest 的消费规则执行，原 using 位置随后失效，退出时跳过；这是相对 C# 的明确迁移差异。

允许 `T?` class 资源：null 分支无钩子，非空分支正常清理。支持受原生 IDisposable 约束的开放泛型 using；具体化后直接使用实际类型 drop。普通 int、未实现原生契约的同名方法类型、无初值、ref 绑定、await using 及显式块／同步顶层程序之外的 using 声明均不获得支持。

## 实现与成本

类型符号保存实际钩子，隐式 drop helper 在字段清理前直接调用；普通可写钩子使用接收者句柄地址，只读钩子遵守已有 payload ABI。显式调用表示为 `HirDispose`，降低为普通值移动和立即 drop；借用来源、活动引用、字段完整性与泛型开放体检查保持。using 直接复用声明和词法块，不增加 finally 状态机。

class 继续为一个指针句柄，payload 只包含已声明字段。不增加资源状态字段、GC、RC 或每对象运行时接口表，已移动状态复用原有清空句柄。该表示不能直接套用于有效零值和已移动零值无法区分的 struct，因此当前明确拒绝 struct 释放钩子，而不静默丢失或重复执行用户代码。

本协议本身不提供一般系统调用、文件／系统句柄库或 FFI 导入；具体文件资源见[RFC 0331](0331-synchronous-file-streams.md)的原生FileStream。用户终结器、异常恢复、异步释放或一般结构体析构仍未开放。部分构造失败属于 panic 终止；后续若支持可恢复失败，须先独立实现有效字段与完整对象钩子的分离。

## 验证边界

直接相关短验证覆盖自动／显式一次释放、逆序局部、父钩子先于字段、移动／覆盖／返回、两种 using、可空资源、集合元素、泛型与身份隔离、只读接收者 ABI、非法字段移出和活动借用。共同 C# 子集只比较正常 using 语法和值，其自动 drop／消费差异使用独立 HIR 事件断言；少量 Release 原生正常／panic 程序检查实际调用。

示例见[原生资源释放](../../examples/class-disposal/README.md)，逐轮结果与修正见[进度](../进度.md)。不以这些检查代替完整生命周期验收，Rust 继续为性能、内存及代码质量主对照；本轮不进行长性能测试或历史回放。
