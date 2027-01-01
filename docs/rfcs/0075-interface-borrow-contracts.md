# RFC 0075：接口借用返回来源契约

状态：原型。扩展 [RFC 0070](0070-static-interface-constraints.md) 与 [RFC 0072](0072-interface-getters-field-mapping.md)，将公共借用来源纳入静态接口契约。Rust 继续作为运行性能、内存与生成代码的主对照。

## 声明与语义

接口方法可使用 C# 的返回目标属性。名称为 `Sharpest.CompilerServices.BorrowedFrom`，支持 `Attribute` 后缀及 `global::` 前缀；短名需要导入该命名空间，或位于该命名空间中。

```csharp
using System;
using Sharpest.CompilerServices;

interface ISelector
{
    [ReadOnlyReceiver]
    [return: BorrowedFrom("first", "second")]
    ReadOnlySpan<char> Select(ReadOnlySpan<char> first,
        ReadOnlySpan<char> second, int which);
}

readonly struct Selector : ISelector
{
    public ReadOnlySpan<char> Select(ReadOnlySpan<char> a,
        ReadOnlySpan<char> b, int which) => which == 0 ? a : b;
}
```

来源以接口声明的参数名称指定，按参数位置绑定；实现可以使用不同名称。字符串 `"this"` 表示接收者。来源名只参与编译期绑定，不构造运行时字符串，也不单独触发文本运行库装载。每个来源必须是接收者、in／ref 输入或按值借用视图／借用聚合输入；普通值、out、scoped 参数、未知名称、重复来源、重复属性、具名属性实参及非字符串字面量均拒绝。一个声明最多64个来源。接收者效果仍由既有 ReadOnlyReceiver／readonly 规则决定，BorrowedFrom 本身不赋予写权限。

契约是候选集合：返回借用可能来自任一列出的输入，以及输入内部的存储。调用者保守保护全部候选，不能依据某个具体实现只保护其中一项。它约束寿命与权限，**不承诺返回指针就是输入根地址，也不承诺某一固定字段偏移**。字段精确来源仍由具体函数的现有推断机制处理。

没有实参的 `[return: BorrowedFrom]` 或 `[return: BorrowedFrom()]` 承诺独立静态空视图来源；不是不受检查的任意静态地址。声明了非空输入集合的实现也可返回独立静态空视图，这提供更强的寿命保证。局部或临时拥有存储仍不能逃逸。

## 支持的成员与实现验证

方法覆盖既有 ref／ref readonly、Span／ReadOnlySpan 和 readonly ref struct 按值借用返回。属性和单 int 索引器覆盖既有按值借用返回，在成员声明上使用无目标属性：

```csharp
interface IWindow
{
    [ReadOnlyReceiver, BorrowedFrom("this")]
    ReadOnlySpan<int> Values { get; }

    [ReadOnlyReceiver, BorrowedFrom("this")]
    ReadOnlySpan<int> this[int start] { get; }
}
```

方法必须写 `return:`；属性／索引器不能把属性放在 get 访问器上，也不写 `return:`。ref／ref readonly 属性和索引器现由 [RFC 0166](0166-reference-getters-indexers.md)沿相同来源契约接通；声明和实现必须精确匹配返回模式。拥有返回和普通 Copy 返回不接受 BorrowedFrom。实现方法／getter 不重复标注，编译器照常推断实际来源；该属性目前只在接口声明上生效。

每个实现的全部非静态推断来源都必须落在各自接口声明的来源位置中。实现多个接口时逐一满足各契约；未使用的实现和开放泛型实现也检查。自动属性读取来自 this，不能通过没有函数体的快捷路径冒充独立静态来源。缺少借用契约报告 SHP3040；属性形式或来源不合法报告 SHP3043；实现超出允许来源报告 SHP3044。

继承查找、菱形去重、遮蔽和歧义沿用既有接口规则。泛型参数自身仍不能是 ref struct／视图类型；返回借用聚合并不放开这项限制。

scoped 参数与实现承诺见 [RFC 0258](0258-scoped-parameters.md)。接口要求不逃逸时，实现不能丢失该承诺；未限定契约可以接受更强的 scoped 实现。BorrowedFrom 只能引用未被 scoped 限定的合法来源。

## 分析与原生表示

开放模板使用接口签名及来源集合完成所有权、逃逸和最后使用检查，未使用模板也执行。整个输入保护根与实际返回指针分开保存；从返回指针继续投影字段时，不得把具体字段索引附到未知的输入根类型上。来源经过泛型转发或字段访问后仍保留整个保护根，防止实际指针类型与权限位置混淆。

具体化后重新绑定实际实现，沿用普通直接调用及 LLVM 优化。开放来源承诺仍参与安全检查，不依靠具体化后的偶然来源精化绕过模板规则。没有新增接口值、装箱、方法表、动态分派、运行时借用表或拥有者分配。

未知内部地址不能直接移出拥有子对象；通过既有 ref 函数在全部正常返回路径恢复有效值的替换方式仍可用。结果的最后使用结束后，源输入恢复相应权限。多个候选和整个输入保护可能保守拒绝实际上不相交的操作；一般来源相关性细化继续待实现。

## 验证范围

[示例](../../examples/interface-borrows/README.md)演示 getter 返回视图与最后使用后的拥有数组替换。共用测试对照 C# 值语义、独立 HIR 资源和 native O0／O2；负例检查未使用模板、契约不匹配、来源失效、只读写入和拥有值移出。手写轨迹检查四种优化／分配器配置下的分配与清理。

[可复用 Rust 主对照](../../benchmarks/interface-borrows/README.md)核对多输入视图选择、静态空视图、拥有缓冲区 getter 的完整返回值、布局与实际堆调用，并保存实际 DLL／IR／反汇编。Rust 使用显式生命周期 trait，Sharpest 具体调用作为额外控制。逐轮计数、失败和成本边界见[验证记录](../2026-12-27-接口借用返回契约.md)。功能与布局检查不能替代运行计时、进程总内存、GC 速度或完整语言验收。
