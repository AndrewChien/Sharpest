# RFC 0051：静态只读属性与位置记录默认参数

状态：原型。继续减少 TinyCsvParser CsvOptions 的源码适配。复用普通函数/HIR/LIR 和已有所有权检查，不增加属性存储、虚表或 CLR 依赖。

## 静态 getter

class、struct、readonly record struct 可声明 static 按值只读属性，使用 `public static T Name => expression;`、`get => expression;` 或 `get { ... }`。沿用 public/internal/private 可见性；属性和字段、方法、嵌套枚举共享声明空间。实例、自定义索引器、自动属性、set/init、属性初始化、ref 返回和属性/访问器附加特性仍拒绝。

每次属性访问直接调用一个普通无参数静态函数，具有正常求值顺序、返回检查及资源清理。返回 Copy 值产生快照，返回拥有值转移独立结果；不缓存、不隐式共享或克隆。getter 可分配和调用普通函数，不能被名称解析器当作无副作用字段或常量。通过所属类型（含 using、限定名和 global::）读取，同一类型内部可非限定读取，局部/参数和实例字段保持已有优先级。经实例读取、当作方法调用、对 getter 赋值或显式取 in/ref/out 地址均拒绝。拥有临时结果的派生视图不能逃逸完整表达式。

## 位置参数默认值

readonly record struct 位置参数可有默认值；必需参数必须位于可选参数之前。默认表达式在声明的词法类型/using 环境绑定并验证，即使记录从未构造也必须有效。当前接受受支持的标量/枚举常量表达式（含 checked/unchecked）、字符串字面量、显式可空的 null，以及合法 default。函数/getter 调用、动态分配和其他非常量表达式拒绝。字符串拼接常量、用户 const 字段和 new 值类型默认表达式暂未开放。

带至少一个显式实参的构造，先按源码顺序求值显式位置/命名实参，然后为遗漏的可选参数补已绑定常量，最后执行对象初始化器。遗漏必需参数、重复/未知名称或乱序命名后继续位置参数仍拒绝。调用者局部变量、同名枚举/类型不改变声明处默认值。

`new R()`、`new R { ... }` 和 default 仍使用值类型无参数默认构造，不把可选位置参数的默认值应用到该路径；这与 C# struct 的隐式无参构造选择一致。string 的语言默认值仍为空，与 C# null 的既有差异需独立记录；显式 null 仍需要 T?。拥有字符串字面量默认值使用既有静态存储句柄，覆盖与释放沿用已有规则。

## 实际采用和验收

CsvOptions 恢复 readonly record struct、Delimiter/QuoteChar/EscapeChar/SkipHeader/CommentCharacter 五字段、后两个可选参数及 Default/Rfc4180 静态预设。Encoding 字段、对应 using/实参仍明确删除：尚无原生 System.Text.Encoding 对象或流/转码实现，不能以占位类型冒充原始完整 API。SkipHeader/CommentCharacter 留给外层读取器，SplitLine 原始叶函数不消费它们。

验证覆盖 C#/HIR/native O0/O2、getter 每次求值及拥有清理、命名参数和初始化器顺序、默认值声明环境/无参构造、拒绝与寿命、原始 CSV oracle，以及 Rust 实际产物。整个 TinyCsvParser、E08、运行性能/内存和构建成本分别验收。
