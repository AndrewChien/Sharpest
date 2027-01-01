# RFC 0166：引用返回属性与索引器

状态：原型。接续 [RFC 0054](0054-instance-getters-indexers.md) 的 getter、[RFC 0013](0013-borrow-returns.md) 的借用返回，以及 [RFC 0075](0075-interface-borrow-contracts.md) 的接口来源契约。

## 声明与使用

普通／泛型 class 和 struct 的计算属性及单 int 索引器支持 `ref T` 与 `ref readonly T` 返回。沿用表达式体、get 表达式体或单个 get 块，返回位置分别写 `=> ref place` 或 `return ref place`。

```csharp
class Cell
{
    public int Value;
    public ref int Current => ref Value;

    [Sharpest.CompilerServices.ReadOnlyReceiver]
    public ref readonly int Frozen { get => ref Value; }

    public ref int this[int index] { get { return ref Value; } }
}

Cell cell = new() { Value = 3 };
ref int current = ref cell.Current;
current += 4;
cell[0]++;
ref readonly int frozen = ref cell.Frozen;
```

`ref` 结果可读写，可作为赋值、复合赋值和增减目标，以及 ref 局部、in／ref／out 实参或引用返回来源。`ref readonly` 结果只能读取和共享借用，不能通过字段、参数或转发改成可写借用。按值 getter 仍返回值，自动属性仍使用其既有字段契约，不能显式取 ref 地址。

返回模式与接收者效果分别声明。普通实例默认独占借用接收者；struct 的 readonly 成员、readonly 类型及 ReadOnlyReceiver 将接收者设为 in。`ref readonly` 本身不推断只读接收者，getter 仍可能在返回只读地址之前修改状态。反过来，只读接收者不能通过 `ref T` 返回其冻结字段。

声明形式参照 C# 规范的[属性](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/language-specification/classes#157-properties)和[索引器](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/language-specification/classes#159-indexers)；共同范围由本机 C# 编译执行核对。Sharpest 的唯一所有权、传递只读和来源寿命以本项目契约为准。

## 来源与所有权

getter 函数体复用普通引用返回的检查：结果类型必须匹配；返回必须是已有位置；来源必须能证明来自借用输入及其支持的固定字段路径、已有合法借用调用或条件引用候选。实例 getter 的 this 是借用输入，int 索引是普通值参数，不能成为可逃逸来源。

局部、按值拥有存储、临时接收者及无锚点递归不能逃逸。只读 getter 的临时拥有接收者即使立即读取返回值，也继续由 SHP3010 保守拒绝。静态 getter 同样须证明来源，本轮没有提供新的静态可变存储或放宽静态寿命。

直接具体调用保护推断出的实际字段及其存储前缀；不相交字段可继续使用，最后使用结束后恢复相应权限。条件引用保护全部可能位置，不根据运行时索引忽略其他候选。返回的指针与权限来源分别保存，调用结果不通过重新计算字段路径代替。

拥有型结果是原存储的借用，不产生克隆或新的拥有者。覆盖借用目标会正确清理旧拥有值；通过 ref 参数取走拥有值后须在所有正常返回路径恢复其存储。不能通过 getter 逃避借用参数完整性或只读拥有字段的限制。

## 接口与泛型

```csharp
interface ICell<T>
{
    [Sharpest.CompilerServices.BorrowedFrom("this")]
    ref T Current { get; }

    [Sharpest.CompilerServices.ReadOnlyReceiver,
     Sharpest.CompilerServices.BorrowedFrom("this")]
    ref readonly T this[int index] { get; }
}
```

接口引用 getter 必须显式声明来源，属性写在成员上，不写 return 目标或 get 访问器目标。缺少来源为 SHP3040；普通值索引、未知名称或错误属性形式为 SHP3043；实现的实际来源超出契约为 SHP3044。实现本身沿已有推断，不重复标注 BorrowedFrom。

实现须是 public 实例 getter，返回类型、返回模式、索引形参与只读接收者效果满足接口。按值自动属性及记录位置属性不能实现引用 getter；ref 和 ref readonly 也不互相代替，错误匹配报 SHP3041。接口来源保守保护完整 this，开放模板不能利用某个具体实现只返回单一字段的事实放松借用。

泛型拥有者和接口具体化保留返回模式与来源契约，包括函数体绑定时才请求的类型实例。接口调用具体化为实际 getter 的直接调用，沿既有泛型规则检查未使用的开放体。

## 降低、边界与验证

声明只将 getter FunctionSymbol 的 ReturnMode 设为 Ref 或 In。函数体、HirCall、所有权分析、LIR 指针结果、解释器及 LLVM 生成复用普通借用返回路径。复合赋值按顺序求一次接收者、索引和 getter，保存地址及旧值，再求右侧并写回；没有新增目标堆对象、借用包装、接口表或分派运行库。

索引器按 [RFC 0231](0231-indexer-arguments.md) 支持多参数、其他按值下标类型及具名实参，重载选择与接口访问器配对见 [RFC 0232](0232-indexer-overloads.md)；借用返回沿普通参数来源契约检查。动态集合元素的引用返回现由 [RFC 0167](0167-element-reference-returns.md)接通，`ref int this[int i] => ref values[i]` 仍须通过完整集合来源保护、可写性和寿命检查。ref 视图或借用聚合句柄、ref 自动属性、set／init 方法体、访问器属性或修饰符和动态接口值继续待实现。未改变 C ABI 对引用返回的限制。

[引用 getter 示例](../../examples/ref-getters/README.md)展示泛型、接口和只读索引器。RefGetterTests 覆盖共同 C# 结果、HIR 分配／清理计数、LLVM 指针调用、少量 Dev／Release native 执行及错误来源、权限和接口匹配。短测的实际结果与修正写入[进度](../进度.md)。这些功能检查不替代 Rust 性能、总内存或编译速度验收。
