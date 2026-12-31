# RFC 0110：标量与字符串 is 模式判断

状态：原型。复用现有模式范围、字符串分类和 switch 控制流，不增加运行时模式对象。

## 源码与语义

沿用 C# 的 `value is pattern`，支持 int／byte／char／bool／枚举的常量、括号、not／and／or、无捕获类型模式与 var _。int／byte／char 支持已有关系模式，常量转换、检查溢出及枚举常量规则与 [RFC 0027](0027-scalar-switch-expressions.md) 的已有标量子集一致。判断返回 bool，无需像 switch 表达式一样穷尽；自身匹配集合为空的模式报 SHP3022。普通常量输入不改变模式可达性，例如 `8 is 7` 为 false。

非空 string 支持编译期字符串常量、括号、not／and／or、var _、string _ 与无捕获 string 类型模式。沿用 [RFC 0109](0109-string-switches.md) 的完整 UTF-8 字节比较，包括空文本、NUL和有效Unicode；不做文化比较或规范化。输入只求值一次，匹配只读借用，不隐式移动、克隆或驻留字符串。借用在生成判断结果前结束，因此后续表达式可以沿既有规则消费或修改原拥有位置。

选择表达式仍有正常求值、确定赋值、移动、借用与清理效果，即使模式覆盖整个域或类型判断结果静态已知，也不能跳过有副作用的输入或绕过无效位置检查。字符串选择临时保持到外围完整表达式结束。is 判断参与已有 if／while／条件、&&／|| 短路和 out 声明作用域，本RFC定义无捕获基础；Copy标量捕获的作用域和条件赋值流另见 [RFC 0113](0113-scalar-is-captures.md)。

## 名称与类型的区分

Roslyn把某些无括号名称（如 `x is Limit`、`text is Words.A`）解析为传统 IsExpression，而非常量模式节点。绑定时先查找能解析的类型；类型存在时遵循 C# 的类型优先规则，包括同名局部常量。当前静态已知的标量／string 类型判断中，同类型为 true，不同类型为 false，不进行数值提升或装箱；两者都仍求值输入。传统类型判断与声明模式有各自的检查，例如 `value is byte` 可以静态为 false，`value is byte _` 仍要求声明模式与输入类型一致。

名称不是类型时再按常量绑定，支持局部常量、成员常量、枚举成员、global::、命名空间导入和泛型所有者。类型语法中的 QualifiedName 与已有 MemberAccess 共用常量解析、接收者遮蔽、访问权限和循环依赖规则，保留原始语法位置与导入上下文；不通过重新解析名称构造失去来源的语法树。普通变量不能成为常量模式，私有枚举类型和私有成员常量保持访问检查。

## 降低与资源

标量模式先绑定为范围集合；字符串先通过 HirStringDiscriminant 分类为0..N，并绑定对应范围。无捕获判断使用普通 HirSwitch：匹配集合返回 true，其补集返回 false；覆盖整个域时只需true分支，传统类型判断静态为false时只需false分支。每种形式都有完整覆盖，不插入匹配失败异常。复用LIR／LLVM分支、标量快照与字符串内容比较，不新增HIR／LIR指令、分配、文本复制、引用计数或运行时类型元数据。

参考执行沿已有独立HIR switch及字节分类执行。借用返回分析沿已有HirSwitch／HirStringDiscriminant遍历输入，不能在is输入中隐藏借用临时。字符串资源计数来自HIR参考执行；原生结果核对不等同原生堆事件或Rust性能／内存验收。

## 保持的边界

可空值的null与状态判断见 [RFC 0048](0048-nullable-values.md)，标量负载与Copy捕获见 [RFC 0114](0114-nullable-is-patterns.md)。Option／Result 的状态与直接负载查询、Copy 捕获见 [RFC 0118](0118-variant-is-patterns.md)。普通string仍不接受null模式。Copy标量捕获见 [RFC 0113](0113-scalar-is-captures.md)；拥有捕获、引用类型／接口测试、装箱、属性／递归／列表模式、枚举关系模式以及不受支持的输入类型另行实现。孤立UTF-16代理项不是有效UTF-8字符串，保持SHP3024；这些边界不能误写为C#本身不允许。

示例见 [is 模式判断](../../examples/is-patterns/README.md)。本特性优先减少已有C#条件判断的迁移改动，不据此宣称达到整体Rust运行性能、内存或编译速度目标。
