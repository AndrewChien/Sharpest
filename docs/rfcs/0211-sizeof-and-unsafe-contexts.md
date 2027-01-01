# RFC 0211：sizeof 与词法 unsafe 上下文

状态：原型。沿用 C# 的 sizeof(Type) 表面语法，查询现有 Sharpest 目标值布局；服务于原生缓冲区、协议数据结构和泛型容器，不引入反射或运行时类型对象。

## 基本类型、枚举与常量

sizeof 的结果类型为 int。当前基本类型大小为 bool／byte／sbyte 各 1 B，char／short／ushort 各 2 B，int 为 4 B；枚举返回已声明底层类型的大小，不取决于成员数或是否含未命名值。

基本类型与枚举的 sizeof 是编译期常量，无需 unsafe。可以用于 const、枚举初值、可选参数、模式常量及已有整数常量转换。普通／全局类型别名保留被查询类型的身份；私有枚举的访问权限仍须验证。

~~~csharp
enum Code : short { Width = sizeof(Code) }
const byte CodeBytes = sizeof(Code); // 2；无需 unsafe
const int IntBits = sizeof(int) * 8;
~~~

常量算术继续遵守既有 checked／unchecked 与溢出规则。不支持的基本类型不会因进入 sizeof 而自动获得数值类型、布局或运算能力。

## 其他值表示与泛型

现有结构体、元组、只读位置记录、唯一 class、字符串、数组／List／Span、委托、可空／Option／Result 及已有借用聚合，可以查询其静态值表示的大小。这里的值表示沿用目标布局，不是分配对象、字符串内容、容器容量或递归拥有图的总内存。

这些查询需要词法 unsafe 上下文，且不是语言层面的编译期常量；后端生成立即数也不允许将其用作 const、可选默认值或模式常量，亦不因此开放隐式 int 常量窄化。

~~~csharp
struct Header { public ushort Kind; public ushort Flags; public int Length; }
static unsafe int RepresentationSize<T>() => sizeof(T);

// 泛型体中的 sizeof(T) 始终不是常量表达式，包含 T = int 的实例。
int bytes = RepresentationSize<Header>();
~~~

类型参数不要求额外的 unmanaged 约束：查询只依赖实际类型的值布局，不读取或复制值。模板先通过现有完整安全检查，具体实例再确定布局。源代码中的 sizeof(T) 保留类型参数查询身份，不能因某次实例化改成 int 或枚举而改变常量转换和 unsafe 要求。

查询不构造值、不调用构造函数或用户运算符、不借用或消费变量，不生成闭包捕获、堆分配或 drop。结果通过独立 HIR／LIR 节点保留到目标布局已知时；LLVM 输出目标大小的立即数。仅被 sizeof 引用的类型也参加既有布局闭包和原生 LLVM 布局核对。

## 目标表示与 C# 迁移边界

当前目标为 Windows x64，使用现有自然对齐与字段顺序契约；sizeof 包含已有的内部及尾部填充，不添加打包、显式偏移或字段重排能力。

| 查询对象 | 当前 Sharpest 大小 | 含义 |
| --- | --- | --- |
| 空 struct | 0 B | 已有零大小值布局；C# 通常为 1 B |
| 仅含 byte 和 int 两字段的 struct | 8 B | 包含自然对齐填充 |
| 唯一 class | 8 B | 拥有句柄，非对象字段负载 |
| string／数组／List／Span | 16 B | 已有原生句柄，非内容／容量字节数 |
| bool? | 1 B | 复用已有 bool niche；C# 表示不同 |

布局相同的 C# 子集通过固定 Roslyn 实际执行对照。原生字符串、容器、空结构体和 niche 等已有表示差异继续明确报告，不能将 CLR 的 sizeof 或 Marshal.SizeOf 当作 Sharpest 布局定义。Rust 对照也必须选择等价的值表示与目标；sizeof 本身不证明完整程序的存活内存或速度目标。

void、静态容器、仅有静态分派契约的接口及其他当前没有值布局的类型拒绝。固定 Roslyn 可在 unsafe 下接受部分托管／静态类型查询并给出警告；Sharpest 的静态容器和接口没有相应运行时值表示，因此不会为兼容该查询虚构布局。

## unsafe 上下文及边界

支持 unsafe { ... }，以及已有类型、方法／构造／运算符／属性声明和局部函数的 unsafe 修饰符。上下文依源码词法嵌套传播，包含内部函数和 lambda；退出声明或块后不影响其他位置。局部函数仍沿用自身声明作用域、泛型、非捕获和借用契约。

结构体／类型参数等查询缺少 unsafe 上下文时报 SHP3067。unsafe 不关闭类型、确定赋值、所有权、借用或来源存活期检查；不因此开放原始指针、fixed、手工借用构造或布局转换。现有安全 stackalloc 规则保持。

示例见 [sizeof](../../examples/sizeof/README.md)，具体验证和中间失败修正写入[进度](../进度.md)。原生 smoke 只验证功能与布局，不增加长时间计时、完整回归或历史回放。
