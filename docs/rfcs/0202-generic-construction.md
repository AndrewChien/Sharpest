# RFC 0202：泛型构造约束与无参构造

状态：原型。扩展[泛型方法](0068-user-generic-methods.md)、[泛型类型](0069-user-generic-types.md)及[泛型接口方法](0169-generic-interface-methods.md)，接通构造约束和具体类型的无参构造。

## 声明及资格

```csharp
static T Make<T>() where T : new() => new T();
static T MakeClass<T>() where T : class, new() => new();
static T MakeValue<T>() where T : unmanaged => new T();
```

方法、静态局部函数、类型和委托的类型参数可以声明 new()。该约束只能出现一次、必须位于全部约束末尾，可与 class 和已有名义接口约束组合；struct／unmanaged 已提供无参构造入口，不能再显式组合 new()。不新增其他类别或类型参数依赖约束。

类型实参必须具有公开无参构造资格。源码 class 有显式构造时必须存在 public 且形参数量为零的声明；internal、private 或带可选形参的构造均不满足，即使调用处本来可以访问它们。没有显式构造的普通 class 使用现有隐式无参构造。当前语言不支持抽象 class，因此不能用抽象类型满足构造约束。

已有非借用 struct、记录、枚举、标量、值类型可空值及 List 适用。string、数组、委托、接口值、静态类型和借用值不能因此成为可构造实参。开放类型参数须已有 new()、struct 或 unmanaged 依据，不能因后来某个具体实参恰有构造函数就放过未约束模板。

约束资格根据原始声明查询，覆盖字段／签名中的提前具体化，不要求先生成构造函数体。泛型转发、泛型类型／委托实参及重载候选筛选复用同一检查；不把内部可访问性误当 public 构造资格。

## 构造、默认值与安全

支持 new T()、有目标的 new() 及空初始化器；带构造实参继续诊断。通过接口 set/init 的非空类型参数对象初始化器由 [RFC 0234](0234-interface-init-initializers.md) 接续，保留真实构造、模板契约和完整拥有字段检查。标量的直接无参 new int()／new byte()／new char()／new bool() 同样生成已有零值。

具体化后使用实际类型的既有构造路径：显式 struct 无参构造、class 初值／构造链、记录零构造、空 List、标量／枚举零值和值类型可空空状态分别沿现有规则处理。已声明的真正无参构造优先于带可选形参的构造。unmanaged 不意味着构造无副作用，不能据此把 new T() 改成 default(T) 或消除构造中的资源操作。

new() 不提供 Copy，也不使不透明 T 获得合法 default(T)。struct 仍可拥有资源，普通默认值规则保持。约束通过只证明构造资格，实际类型仍须通过已有完整初始化检查；例如仅靠调用者对象初始化器才能补齐 Leaf 字段的隐式 class／struct，不能用 new T() 隐藏缺失初始化。失败时拒绝编译，不生成无效零句柄。

新建值正常获得所有权，参数／返回／赋值沿现有规则转交；ref 替换清理旧拥有值。重复创建产生独立值，各自构造和释放。未赋值读取、重复移动、借用到局部的返回及其他安全检查保持，未使用模板也检查。

## 模板与表示

类型参数保留显式构造约束及有效构造能力；接口方法实现匹配比较该约束，在替换外层类型参数和重新命名方法参数时保留它。接口实现不能增加或删除 new()，普通与 static abstract 泛型接口调用沿已有静态分派直接绑定实现。

开放体安全分析使用带类型参数的临时 HIR 值；它仅表示待构造的新值，不声明实际结果等于 default(T)。具体体从原始语法重新绑定，选择真实构造路径，开放函数随后移出最终执行图。该分析值不进入原生执行；不增加专用运行时操作、反射、装箱、CLR 泛型字典或默认值工厂。

具体工厂沿现有定义身份与类型实参缓存去重；生成 HIR 中的构造直接引用实际构造函数。没有新增对象头、有效位图或额外实例存储，实际 class／字段／容器的分配仍由原有表示决定。

## 验证与参考

固定 Roslyn4.14.0、C#12实际编译／执行检查共同值、构造选择、公开资格、约束顺序与转发、泛型接口签名及非法声明。结合资源计数、LLVM 发射、具体工厂去重与真实构造 HIR 检查，并执行一次限时 Release 原生示例。

官方参考：[new 约束](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/keywords/new-constraint)及[C# 类规范](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/language-specification/classes)。这些在线页面可能包含较新语言版本内容，共同语义仍以项目固定 Roslyn C#12 的实际结果为准。

示例见[泛型构造](../../examples/generic-construction/README.md)，实际范围、失败与修正见[进度](../进度.md)。不以功能或单次构建验证代替 Rust 性能／内存、编译速度或完整语言验收。
