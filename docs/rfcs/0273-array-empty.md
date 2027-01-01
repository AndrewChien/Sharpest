# RFC 0273：System.Array.Empty 工厂

状态：原型。补充根设计第5.5／8.3节的数组工厂，以已有一维拥有数组提供常用 C# 入口。

## 接口与表示

```csharp
using System;

int[] values = Array.Empty<int>();
Owner[] owners = Array.Empty<Owner>();
```

System.Array.Empty<T>() 返回长度为零的 T[]。T 必须是 Sharpest 已允许的连续存储元素；包括已有标量、枚举、可空、委托、Copy／拥有结构体、唯一 class、string 及拥有数组。空数组不构造元素，不调用元素的无参或其他构造函数，不要求元素有合法默认值。

空数组沿既有原生数组句柄表示，不请求数据缓冲区或生成每类型缓存对象。正常清理不逐项调用 drop，也不请求释放空缓冲区。该工厂返回一个遵守普通所有权规则的数组值，不能因为长度为零而在移动后继续使用旧变量。

不提供 CLR 数组对象身份、单例引用身份、协变或动态 System.Array 基类。重复调用得到可分别保存和移动的零长度数组值；不能把它解释为依赖引用相等的 .NET 单例保证。数组默认值仍不合法，Array.Empty<T>() 是显式工厂，不把 default(T[]) 改成空数组。

## 普通源码门面

门面位于编译器内嵌源码 Runtime/Array.sp：

```csharp
namespace System
{
    public static class Array
    {
        public static T[] Empty<T>() => new T[0];
    }
}
```

源码出现 Array 标识符、且未声明 System.Array 同全名类型或命名空间时注入该门面，沿既有类型收集、命名空间导入、泛型开放体检查和具体化绑定。实现不增加专用 HIR／LIR 节点、解释器分支、LLVM helper 或运行时对象布局。

普通／全局 using System、global::System.Array、类型／命名空间别名、using static／global using static 及显式具体化方法组都按普通方法规则使用。多个 .sp 输入的全局导入不依赖文件顺序；同名源码类型、同全名 System.Array 或局部值沿既有名称解析遮蔽门面，不拦截所有名为 Array.Empty 的表达式。

泛型调用可以从外层方法继续传入 T，不新增 unmanaged 约束；零长度构造本来就不需要元素默认初始化。Empty 无实参，无法从实参推断 T，调用者应显式提供类型实参或使用已有精确方法组推断规则。缺少类型来源、错误泛型元数、额外实参和未知方法沿普通泛型／方法诊断，不静默转发 CLR。

## 生命周期与边界

结果可保存于局部／拥有字段、按值传入和返回、移动、转交迭代器，或从稳定局部建立只读／可写视图。空输入 foreach／消费迭代不访问元素，覆盖原有非空数组时照常释放被覆盖的资源。

零长度不放宽来源寿命和借用规则。直接将临时拥有数组作为局部 Span／ReadOnlySpan 的可逃逸来源仍拒绝，需先保存数组所有者；不因没有数据缓冲区而伪装成静态来源。索引任意元素仍越界 panic，不能把零长度当作跳过边界检查的理由。

现有数组元素限制继续适用：Span／ReadOnlySpan、List、消费迭代器、ref struct 和静态类型等不能作为该工厂的元素。矩形多维数组、完整 CLR 基类接口和一般 BCL 元数据加载不属于本功能。Array.Reverse 另见 [RFC 0274](0274-array-reverse.md)，Array.Sort 单数组入口见 [RFC 0275](0275-array-sort.md)，Array.BinarySearch 见 [RFC 0276](0276-array-binary-search.md)，其余 Array 静态方法仍未开放。

## 验证范围

只运行直接相关短检查：常用标量及已有非标量元素、拥有元素无构造、零分配／释放、覆盖清理、普通／全局导入与别名／静态导入、方法组、泛型调用、源码遮蔽、错误形状、元素限制、移动后使用和临时来源拒绝。原生限一个短组合及一个空数组越界 panic。

可执行输入见 [array-empty](../../examples/array-empty/README.md)，实际批次与测试修正见 [进度](../进度.md)。不运行完整回归、旧原生矩阵、长性能校准或历史回放；Rust 仍是性能、内存和生成代码质量的主对照，.NET 只核对共同语义。当前零分配资源契约不构成整体性能或内存验收结论。
