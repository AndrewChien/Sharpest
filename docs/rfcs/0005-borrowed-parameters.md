# RFC 0005：函数 in/ref 借用参数

日期：2026-12-23  
状态：受限原型已实现；完整借用语言和外部安全评审尚未完成。  
依赖：RFC 0003 存储生命周期、RFC 0004 唯一对象。

## 当前范围

支持 int、bool、Copy struct 和唯一 class 的 in/ref 参数、重借用、递归调用、字段位置和临时接收者字段。后续 RFC 0006 将契约扩展到 class 直接拥有 class 字段的子树与字段位置，RFC 0007 接通拥有型 struct 及其混合内嵌字段借用。借用只持续到同步调用完成，不返回或保存借用地址。out、ref 局部/返回、指针、闭包、异步和线程不在本 RFC 原始范围内；后续 scoped 参数与不逃逸承诺见 [RFC 0258](0258-scoped-parameters.md)。

这些是 Sharpest 的资源契约。C# 的 in class 仅限制句柄赋值，Sharpest 的 in 还冻结对象负载；不能把 C# 的只读引用直接等同于本规则。内部 ABI 尚未稳定，外部 C ABI 继续仅开放按值 int 参数与 int/void 返回。

## 参数和调用规则

| 形式 | 访问和责任 | 调用点 |
| --- | --- | --- |
| T value | Copy 值复制；class 拥有权移动给被调用方 | 普通实参 |
| in T value | 共享只读借用，冻结位置及其负载，不负责 drop | 可省略 in；显式 in 要求位置 |
| ref T value | 独占借用调用者的位置，允许写入；class 可替换对象 | 必须显式 ref 且要求位置 |

in 参数不能赋值、修改字段、作为 ref 实参或移出拥有值。多个共享只读借用可以重叠。省略 in 时，可借用表达式产生的临时值；该临时在调用完成后按完整表达式规则清理。显式 in/ref 可借用变量或字段位置，包括 Make().Value 这样的临时 class 字段；接收者只求值一次，临时拥有者保持有效至调用结束。

ref class 借用的是调用者的句柄位置。n=Make(9) 立即释放旧对象并替换调用者的值；也允许先移出旧对象，再恢复该位置，并把旧对象返回。所有正常返回路径必须恢复成有效拥有值。不能从 ref 参数移出对象后直接返回，留下无效的调用者位置。panic 仍终止进程，没有新增展开保证。

```csharp
static Node Replace(ref Node value,int next)
{
    Node old=value;
    value=new() { Value=next };
    return old;
}
```

普通局部在调用后仍承担其当前对象的清理责任。被借用参数本身不做 lifetime.start/end、不置空调用者存储、不在函数退出时 drop 调用者对象。通过 ref 主动替换旧对象时发生的 drop 属于赋值操作。

## 求值、冲突和确定初始化

实参从左到右求值，借用保持到调用返回，再逆序结束。最初实现会立即建立独占借用；2026-12-24 的 RFC 0009 已将 ref 实参扩展为两阶段：先保留位置，求完其他实参后激活独占借用。因此以下两种写法现在均可执行：

```csharp
Replace(ref n,n.Value+1); // 允许：保留位置后读取，进入调用前激活
int next=n.Value+1;
Replace(ref n,next);     // 允许：先保存按值快照
```

位置用根槽位和字段索引路径标识。空路径覆盖整个根；相同路径或分段父子路径重叠，兄弟字段不重叠。Two(ref p.X,ref p.Y) 可以执行；借用整个 p 时不能同时写 p.X；借用 n.Value 时不能移动、替换或释放整个 n。路径按段比较，索引 1 不会误判成索引 10 的父路径。

字段赋值右侧的根对象保留在本 RFC 初期仍较保守；后续 RFC 0010 已独立替换为精细地址保留，普通 in/ref 值借用的冲突规则不变。被借位置必须确定初始化；部分初始化的 Copy struct 可借已初始化字段，不能整体借用。所有权分析中的 Copy backing storage 有效标记不替代确定初始化检查。

ref 调用会使对应根位置的整数区间事实失效，避免调用把非负值改成负数后仍错误选择 urem；先前已保存的值快照保持独立事实。

## 编译和原生表示

HIR 明确保存 ParameterMode 和 HirBorrowArgument。LIR 的参数槽位区分拥有值与借用，调用实参区分按值 Operand 与引用 Place/Loan。BorrowStart 在实参求值期间发射，BorrowEnd 在调用之后发射。

SourceOwnership 将当前函数的所有槽位、字段读写、借用起止和调用接入 Ownership IR。按值 class 实参被消费，in/ref 实参访问对应 loan。借用参数在退出边界检查有效，不做 DropOwner；in 拥有值移动报 OWN2006，ref 在某个正常退出路径未恢复会报 OWN2001。前端阻止 in 根的写入和可写重借用。

内部 LLVM ABI：

- in 标量/Copy struct 传位置地址；ref 各类型传可写位置地址。ref class 因此可以替换调用者句柄。
- in class 冻结句柄和负载，内部直接传 payload 地址。在函数入口用不拥有资源的局部句柄适配现有 LIR，发布优化消除该适配，递归调用不再多解引用句柄位置。
- in 参数标注 nocapture readonly，ref 参数标注 noalias nocapture。借用地址不能逃逸，调用检查排除重叠的可写访问；返回从 ref 位置移出的拥有对象不等同于返回该位置的地址。
- 没有人工给所有 in 加 noalias，或增加未经证明的 dereferenceable、align 和宽泛 memory 效果属性。未来允许地址逃逸、内部可变性或新拥有类型时，必须重新验证这些承诺。

不为 borrowed 参数引入自身资源清理，也不因只有 borrowed class 的函数引入堆运行库。普通业务函数可正常内联；没有为了基准给 Sharpest 单独强制内联。

## 独立执行和验证

HIR 解释器以 Cell 和 RuntimePlace 表达调用者位置；struct 路径更新重建值，class payload 原地更新，ref class 替换更新共享的句柄位置。临时字段接收者仅执行一次，资源管理仍使用 HIR 的作用域和完整表达式根，不重放 LIR 清理。

34 个借用正例与原有 36 个拥有正例在实际 C#、独立 HIR、native dev/release 比较共同输出；C# 不验证 Sharpest 的冻结和移动语义。另有调用/函数体负例、字段路径所有权检查、区间失效和借用外部 ABI 拒绝测试。原生观察测试逐项核对真实 HeapAlloc/HeapFree 身份、顺序、成功状态、峰值对象和独立 HIR 事件；实际递归基准另以 4 轮小输入核对 4 次分配及释放。观察回调产物移除可消除的 allocator 属性。

未仪器化发布产物另验证输出、简单分配消除及递归 in class 不保留句柄 load/alloca。Rust 是布局、优化后 IR、实际 DLL 机器码与耗时的主对照，记录见 benchmarks/codegen/2026-12-23-borrowed-objects.md。相似机器码不等于完成性能和内存验收。
