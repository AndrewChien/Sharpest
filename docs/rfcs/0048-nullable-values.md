# RFC 0048：可空值与惰性合并

状态：原型。落实根方案 5.4 的显式 `T?`，并减少 TinyCsvParser 叶函数错误输出的适配。沿用原生值布局、所有权和活动分支清理，不引入 CLR Nullable 或装箱对象。

## 类型与表示

`T?` 是与 `T`、`Option<T>` 分别不同的类型，包含 null 和一个有效 T 两种状态。标量、枚举、非静态 class/struct/Copy 记录、字符串、拥有集合及内建失败值均可作为负载。Span/ReadOnlySpan 和直接重复可空包装拒绝。当前拼写为 `T?`；`Nullable<T>` / `System.Nullable<T>` 尚未绑定。

`default(T?)`、目标类型 default、`new T?()` 和上下文中的 null 都产生空状态。非空 T 仍按既有有效性规则初始化，普通 class 不因引入 null 字面量而允许 null。`var x = null` 缺少目标类型，拒绝。

物理表示复用 Option 的已验证标签、重叠 payload、niche 与逻辑默认值协议；类型身份保持独立。全部成员 Copy 时可空值才是 Copy；拥有负载仍唯一。`int?` 大小/对齐为 8/4 B，`bool?` 为 1/1 B，唯一 class 的 `T?` 为 8/8 B。五个 int 的 CSV 错误负载为 20 B，可空后 24/4 B。空状态只表示没有活动负载，不能据标签读取未初始化的 T。

布局压缩只使用已证明的无效表示：int/char/开放枚举不能借用有效底层值来编码 null。语法映射不改变 Rust 主对照、实际存活内存与部署体积的验收要求。

## 构造、转换与属性

支持从同一个 T 隐式构造非空 T?；既有 int 常量到 byte、byte/char 到 int、适用零到枚举转换可在提升时使用。构造可以拼写 `new T?(value)`，仅接受零个或一个按值实参。拥有 T 转入 T? 时移动。非空目标类型 `new(...)` 在 T? 上下文构造 T 再提升。

显式 `(T)nullable` 提取负载；空状态触发现有 panic，原生退出 70，不展开栈。Copy 负载复制，拥有负载消费整个可空值；不能从 in/只读来源消费，ref/out 来源在正常返回前须恢复。普通向 T? 的显式转换复用提升。跨不同可空负载的数值转换尚未开放。

`HasValue` 只读观察状态。Copy 负载的 `Value` 返回值快照，空时 panic，不是可写字段或 ref 地址。拥有负载的 Value 拒绝，以免 getter 暗中移动、克隆或增加引用计数；使用显式转换、消费式 switch 或 `??`。这比 C# 的引用复制语义更严格。

`T?` 不能借用 Option 的工厂/IsSome/Unwrap API，也不能与 Option 隐式互换。当前统一实现的 HasValue 不代表可空引用与 C# Nullable<T> 的完整成员兼容；可空引用迁移优先使用 null 模式。

## 查询与合并

`value == null`、`null != value`、`is null`、`is not null`、`is { }` 与相应 not/括号组合只查询状态，不消费拥有来源。is的标量负载模式、Copy捕获与静态模式收窄见 [RFC 0114](0114-nullable-is-patterns.md)；拥有捕获和原位置的流敏感类型细化仍未开放，拥有提取可使用消费式switch表达式或语句。

`left ?? right` 先求值并保存 left 一次，只有 null 时才求值 right。右侧到 T／T?、左侧负载／T? 到右侧类型的现有隐式转换依次参与选择，允许结果为更宽整数或其他受支持类型；规则、元组及泛型保持见 [RFC 0183](0183-coalesce-conversions.md)。拥有 left 按值消费，非空负载仅转交一次；未选中的右侧没有副作用、分配或清理。选中右侧期间 left 已保存，不能重读或重新求值来源。

可写位置的 `??=` 支持条件安装、按右侧确定结果类型及拥有结果移动／只读观察，见 [RFC 0120](0120-null-coalescing-assignment.md)。它在独立语句中保留目标的拥有负载，按值使用拥有结果时仍执行移动。条件成员／方法／元素访问 `?.`／`?[]` 按 [RFC 0121](0121-conditional-access.md) 跳过空分支，Copy 负载使用快照，拥有负载借用原位；拥有 struct 的可写方法会修改原负载。

采用现有 HIR variant-switch 表达两分支，复用已验证的正常路径清理。Copy 输入保存值快照；拥有输入转交活动分支，并清理剩余仍有的值。数组/List/视图元素不能直接移出拥有可空值，继续使用正常返回前恢复来源的 ref 替换函数。

## 模式与存储

switch 表达式支持 null、标量常量／关系／逻辑负载模式、底层类型捕获、`{ } name`、var/丢弃及 when 守卫，检查空状态与完整负载域的穷尽和不可达。底层类型捕获仅匹配非空分支；var按进入模式的静态类型绑定，and右侧沿左侧收窄，not不收窄。拥有负载在guard中只读，选中后才能转交，详见 [RFC 0115](0115-nullable-switch-patterns.md)。可空switch语句按 [RFC 0116](0116-nullable-switch-statements.md) 支持相同负载范围、守卫、拥有捕获与goto case null，允许不穷尽并清理未转交快照。复杂嵌套属性模式仍未开放；is中的Copy负载查询见 [RFC 0114](0114-nullable-is-patterns.md)，查询与消费契约保持独立。

字段、局部、参数/返回、in/ref/out、数组/List/Span、foreach 与 Copy 记录成员沿用既有初始化、借用、移动与 drop 规则。可空拥有元素数组允许默认全为空，随后可逐槽安装；正常清理只释放非空元素，再释放缓冲区。

## 范围与实际采用

本 RFC 不宣称完整 C# 可空运算兼容。标量提升算术、位运算、相等／关系比较及 bool? 三值逻辑现按 [RFC 0122](0122-lifted-scalar-operators.md) 处理，双侧先快照，再检查状态与读取活动负载。可空复合赋值与前后置增减按 [RFC 0123](0123-nullable-scalar-updates.md) 处理，目标与旧值各求一次，按目标类型窄化写回并返回独立快照。值类型负载的 GetValueOrDefault()／GetValueOrDefault(defaultValue) 按 [RFC 0184](0184-nullable-get-value-or-default.md) 检查默认值有效性，显式默认实参始终执行，拥有接收者消费且未选默认值正常清理。拥有／记录相等、null-forgiving、nullable 注解流分析、一般可空数值跨类型转换及用户运算符尚未开放。错误的或不支持的类型/操作必须给诊断，不能通过未验证的 LLVM 假设默认非空。

CSV 探针将错误码与位置两个 out 值合为 `out CsvParseError? error`，并恢复显式 recordIndex、lineNumber 入参。错误记录保存 record/line/column/code/position；无错为 null，原始溢出和行尾未闭合引号行为不变。原始 `CsvMappingError` 仍含拥有 string 与自定义格式化，本轮不将它伪装成已完整迁移；消息文本、原始错误类型名、实例选项和外层泛型读取器仍有适配。

正确性需覆盖实际 C#/HIR/native O0/O2、空与非空、惰性分支、Copy 快照、拥有值消费、只读拒绝、正常恢复、容器清理和空提取 panic。Rust 使用等价 Option 值为主要表示/代码生成对照；C# 作为语义 oracle，内存/运行性能不由 C# 对照或局部指令数代替。
