# RFC 0279：只读记录自动相等契约

状态：原型。补齐现有只读记录合成相等与 [IEquatable 序列操作](0267-equatable-sequences.md)之间的名义接口登记，减少 C# 记录迁移时的重复声明。

## 声明与适用条件

~~~csharp
readonly record struct Row(int Key);
readonly record struct Box<T>(T Value);

Row[] rows = { new(7), new(1), new(7) };
int first = Array.IndexOf(rows, new Row(7));     // 0
int last = Array.LastIndexOf(rows, new Row(7)); // 2

static bool Same<T>(T left, T right) where T : unmanaged, IEquatable<T>
    => left.Equals(right);
~~~

闭合、非借用 Copy 的 readonly record struct 自动名义实现 `System.IEquatable<Self>`，复用原有 public bool Equals(Self other)。不要求在基表重复写接口，普通、泛型具体化、嵌套记录和 partial 记录均适用。可用于已有 Array.IndexOf／LastIndexOf、Span／ReadOnlySpan 相等搜索与 SequenceEqual、List 相等查询及 Remove，以及方法／类型的相同接口约束。

接口登记不要求 unmanaged。含 int? 等可空字段的 Copy 记录也可获得契约，仍遵守来源构造规则：目前栈视图构造要求 unmanaged，此类记录可通过数组构造并取得只读视图。泛型方法若使用 unmanaged 约束，实际记录须单独满足该约束。

显式 `IEquatable<Self>` 或继承接口闭包已含同一身份时不重复登记，其他已声明接口保留；普通 struct 的同名 Equals、其他命名空间同名接口和 IEquatable<其他类型> 不替代自身契约。内嵌 Runtime/Equality.sp 在实际存在只读记录或源码出现 IEquatable 时按需注入，尊重同全名、同泛型元数的源码声明。

## 相等、泛型与拥有边界

沿用记录现有结构相等，完整字段递归参与比较；浮点 NaN 相等、正负零相等，可空字段先比较标签、只读取活动负载。宽记录与零大小记录保持既有布局及结果。此次登记不改变字段相等、哈希或用户运算符选择，不增加普通 struct 的 ValueType.Equals、object 相等、接口值、装箱或虚分派。含普通结构字段的记录仍采用 Sharpest 既有递归字段规则，不因此承诺与 C# 对用户字段 Equals 的调用行为一致。

含不透明类型参数的开放记录不凭 unmanaged 获得结构相等／哈希证明，也不自动获得本按值接口。Box<int> 等闭合类型按实际字段登记，后期方法具体化才产生的构造类型同样处理；这不放宽未使用模板的检查。

string、数组、唯一 class 或其他拥有字段可使记录非 Copy。拥有记录不自动登记本接口，保持原有移动、清理及合法的借用式比较；不能以按值接口隐式复制拥有值。可写记录、record class、精确替换记录合成 Equals／GetHashCode 继续沿既有未开放边界。

## 实现与成本

全部字段声明收集并通过布局检查后，再判断记录 Copy 性质并登记接口；不能在字段未完成时把稍后声明的拥有结构误判为 Copy。初次约束检查前处理现有构造类型，后续具体化在实际字段完成后、成员匹配前处理新类型。接口身份及泛型实例缓存复用现有机制，继承闭包去重。

记录原有合成 Equals 直接匹配名义契约；受约束调用和集合 helper 继续静态调用具体方法。没有新增记录字段、类型标签、运行时字典、适配对象、集合缓冲区副本或查询堆分配，值快照与用户方法自己的成本仍按既有算法计入。

Rust 继续作为性能、内存和机器码质量主对照。本契约只补充语言能力，不能据名义登记或短功能检查宣称整体性能／内存、编译时间或相对 GC 速度目标达成。

## 验证与示例

直接相关短检查覆盖共同 C# 结果、接口约束、具体化、partial 文件顺序、自身接口身份与去重、其他接口、可空字段、NaN／零、枚举、宽值和零大小值。拥有资源、普通结构同名方法、不透明开放记录和其他命名空间接口保持拒绝；后声明拥有字段不得误加接口。

原生只运行一个组合，复用现有搜索与静态分派后端，不扩展旧原生矩阵。另运行记录、泛型及集合的相关非原生短回归，实际失败、修正和验证范围写入 [进度](../进度.md)。示例见 [record-equality](../../examples/record-equality/README.md)。
