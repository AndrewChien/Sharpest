# RFC 0238：条件访问的消费式释放

状态：原型。在 [RFC 0237](0237-class-disposal-and-using.md) 的 class 资源契约上，开放直接 `resource?.Dispose()`，复用普通消费与 drop。

## 语义

```csharp
using System;

class Resource : IDisposable
{
    public void Dispose() { }
}

static class Program
{
    static int Main()
    {
        Resource? resource = new Resource();
        resource?.Dispose();
        return 0;
    }
}
```

先按普通方法查找、重载及接口身份规则绑定条件调用。仅当实际目标为原生消费式 Dispose，且直接释放本次条件接收者时，整个表达式消费原始拥有值；它的类型可为非空 class 或可空 class。非空值运行同一 drop：先执行资源钩子，再清理拥有字段及对象；空值跳过钩子。

原始表达式只求值一次。返回拥有资源的调用、普通拥有者的可移动字段、using 绑定、泛型 class 及受原生 IDisposable 约束的 class 类型参数，沿已有规则处理。using 退出时不会再次释放已经消费的值。

调用后原位置在两条空值分支上均视为已消费，不能观察、再次释放或传递；即使源码初始化为 null 也如此。可写普通局部可以重新初始化后再用，using 绑定依原约定不能重新赋值。这是 Sharpest 的消费契约，与 C# 中可重复调用、调用后仍保留引用的习惯有差异。

## 保留的边界

- 普通同名方法、其他来源接口的同名方法和未选中的重载不获得消费效果。普通 `value?.Method()` 仍借用接收者，Copy 结果及独立拥有结果沿已有条件访问处理。
- in／只读借用、活动引用、未初始化及已移动值继续接受所有权检查；只读接收者 ABI 不赋予消费借用拥有者的权限。
- 数组／视图的拥有元素及带释放钩子对象的拥有字段仍不能按值移出。`owner?.Field?.Dispose()` 也不能借条件访问获得移出其借用投影的权限；链中方法返回的独立拥有值按实际来源检查。
- class 的 this 不能消费；`this?.Dispose()` 与 `this.Dispose()` 一样拒绝，避免递归释放整个对象。
- 不开放条件赋值、struct 释放钩子、await using 或异常展开。panic 保持终止语义，不承诺继续用户清理。

## 实现与成本

绑定实际调用之后，若结果为释放本次临时接收者的 HirDispose，直接改为释放原始输入。无需新增 HIR／LIR 指令、运行时状态或对象布局；解释器和 LLVM 均复用已有可空拥有值的 drop 与原生释放钩子，不先借出负载再试图移动。普通条件访问的借用投影保持原实现。

针对性短验证检查单次求值、空／非空分支、using、泛型、普通字段移动、消费后失效、只读与内部位置限制，并运行少量有超时限制的 Release 原生正常／panic 程序。验证范围及失败修正记录在[进度](../进度.md)，不据此宣称完整生命周期或 Rust 性能／内存目标已经完成。

示例见[原生 class 资源释放](../../examples/class-disposal/README.md)。
