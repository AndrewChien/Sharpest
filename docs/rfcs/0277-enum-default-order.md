# RFC 0277：枚举默认排序与二分查询

状态：原型。扩展已有 Span、List、Array 的默认顺序，不新增容器、比较器对象或运行库。

## 顺序与接口

```csharp
enum State : sbyte { Failed = -7, Ready = 0, Done = 7, Alias = Ready }

State[] values = { State.Done, State.Failed, State.Ready };
Array.Sort(values);
int hit = Array.BinarySearch(values, State.Alias); // 1
int missing = Array.BinarySearch(values, (State)2); // ~2
```

枚举按底层整数的数值升序比较：sbyte／short／int／long 使用有符号顺序，byte／ushort／uint／ulong 使用无符号顺序。省略底层声明的枚举沿 int。声明次序不影响结果，成员别名值相等，未命名值与命名值使用同一开放整数值域；不能按成员名称、声明序号、相减后截断的结果或装箱对象排序。

开放以下既有入口的枚举默认顺序：

- Span<E>.Sort()、List<E>.Sort()、Array.Sort<E> 完整／范围形式。
- Span<E>／ReadOnlySpan<E>.BinarySearch(E)、List<E>.BinarySearch(E)、Array.BinarySearch<E> 完整／范围形式。
- List 的双参数查询及范围排序／查询，以 null 或无类型 default 选择默认顺序。显式结构体 IComparer 和 Comparison 继续覆盖默认顺序。

排序不稳定，重复值的命中不保证首项。查询要求指定窗口已按相同顺序排列，不扫描或修复有序性。Span 结果相对当前视图；List 和 Array 范围结果是完整容器的绝对下标或绝对插入点取反。空窗口仍返回 ~index，已有范围检查、求值顺序、来源借用和查询后权限恢复保持。

枚举保持独立类型，不能隐式混用其他枚举或普通整数针值；既有常量零转换规则不变。不会因此开放 enum 的一般数值泛型运算、可空枚举默认顺序、接口值／装箱、Comparer<E>.Default 或额外重载。

## 泛型与 C# 迁移

Array 默认排序／查询及既有 Span／List 排序的 unmanaged 模板在具体化后接受枚举，仍拒绝没有默认顺序的普通 Copy 结构体。直接 Span／ReadOnlySpan.BinarySearch 的开放模板仍需已有默认顺序证明；本 RFC 不引入 enum 泛型约束或伪造 IComparable<E> 接口实现。

Array／List 的共同 API 可与 C# 12 核对结果。C# 12 的直接 Span 枚举 BinarySearch 受其泛型接口约束限制，不能直接使用；Sharpest 的同元素枚举查询是显式扩展，按本 RFC 的底层数值顺序执行。该扩展不等于给枚举增加可调用的 CompareTo 成员或接口实现。

Rust 的对应开放值域应使用同底层整数的透明 newtype；未命名位模式不能当作 Rust 封闭判别枚举值。本 RFC 的功能检查不构成 Rust 性能、内存或生成代码目标的验收。

## 实现与资源

前端仅在六处默认顺序选择中解包枚举底层类型，不扩大一般 IsNumeric／整数运算的类型集合。解释器复用 IntegerTypes.Value 对底层整数值的解释，包括高位 uint／ulong。

LLVM 的排序与查询 helper 身份及比较指令均按底层类型取得有符号性。同位宽、同符号性的枚举与整数共享 helper；有符号和无符号 helper 必须分开，避免模块内去重改变比较语义。元素直接使用底层整数布局，不引入装箱、反射或额外元素标签。

复用现有原地 introsort 及有界二分查询，不新增算法 IR。排序最坏 O(n log n)、辅助栈 O(log n)，查询 O(log(n+1))、标量辅助存储 O(1)；算法自身不新增堆分配。来源构造、容器扩容及显式用户回调成本分别计入。

## 验证

只做直接相关短检查：8 种底层类型的极值／符号位、别名和未命名值、范围外保持、绝对插入点、重复值、空窗口、unmanaged 具体化、类型／借用边界及 helper 共享。一个原生组合覆盖全部底层类型和短长度分区；不扩展旧原生矩阵或长性能测试。实际批次与保留失败写入 [进度](../进度.md)，可运行示例见 [enum-order](../../examples/enum-order/README.md)。
