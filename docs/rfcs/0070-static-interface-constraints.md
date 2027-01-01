# RFC 0070：接口约束与静态分派

状态：原型。落实根设计 §7.1／§7.3，接续 [RFC 0068](0068-user-generic-methods.md) 和 [RFC 0069](0069-user-generic-types.md)。Rust 是性能、内存和生成代码的主对照。

## 声明与约束

使用 C# 的普通／泛型 `interface`、实现基表和 `where T : IContract` 语法。接口是名义契约；具有同名方法但没有声明实现接口的类型不能满足约束。支持接口继承、菱形继承、多个接口约束，以及首位的单一 class／struct／unmanaged 类别约束与接口组合。构造接口的类型实参身份参与匹配，`IRead<int>` 不等于 `IRead<bool>`。

末尾new()构造约束及其组合由 [RFC 0202](0202-generic-construction.md) 接续；接口要求与公开无参构造资格分别检查，具体化保持两者。

全部类型参数建立身份后再绑定约束，允许后续参数出现在前面参数的接口实参中，以及 `where T : IRead<T>` 这样的自身约束。构造约束形状时暂缓递归的成员资格判定，完成身份替换后再检查；这不取消实际实参约束或实现检查。继承环和不断增长的接口实例依赖必须诊断；沿用用户泛型的有限实例预算。

```csharp
interface IRead<T>
{
    [Sharpest.CompilerServices.ReadOnlyReceiver]
    T Read();
}

readonly struct Number : IRead<int>
{
    public readonly int Value;
    public Number(int value) { Value = value; }
    public int Read() => Value;
}

static class Reader
{
    public static V Read<C, V>(in C value) where C : IRead<V>
        => value.Read();
}
```

该代码保留 C# 的接口与泛型写法，ReadOnlyReceiver 是既有 Sharpest 效果属性。以 C# 编译时须提供该属性定义；C# 不会替 Sharpest 执行其所有权效果检查。

## 成员、接收者与安全检查

接口支持无函数体的实例方法（方法自身的泛型参数见 [RFC 0169](0169-generic-interface-methods.md)）及 [RFC 0170](0170-static-abstract-interface-methods.md) 的静态抽象方法、[RFC 0171](0171-static-abstract-interface-properties.md) 的静态抽象 get 属性，以及 [RFC 0072](0072-interface-getters-field-mapping.md) 的按值 getter／单 int 索引器。方法支持普通／拥有值返回和普通值、in／ref／out 参数。实例接口方法的默认接收者为 ref；标注 ReadOnlyReceiver 后为 in。实现须为 public 方法，静态／实例形式与契约一致；静态方法通过受约束类型参数调用且无接收者。参数类型、参数模式、返回类型和返回模式精确匹配。Copy 记录已有的 public 合成实例方法也参与相同检查，包含 Deconstruct；拥有记录不会因声明接口而合成解构，见 [RFC 0129](0129-deconstruct-foreach.md)。只读实现可以满足可写接收者契约；需要可写接收者的实现不能满足只读契约。readonly struct 的既有只读接收者规则继续适用。

未使用的接口实现、泛型方法和泛型类型成员也检查。开放 T 只获得约束已证明的能力，接口约束或 struct 约束本身都不证明 Copy、合法 default 或重复消费安全。调用通过既有接收者借用、out 初始化、拥有值转交和作用域清理检查。

查找成员先展开接口继承并去重，再按派生关系选择最具体声明。共同祖先在菱形继承中只计算一次；无继承关系的不同接口具有同名可见方法时报告歧义，不按声明顺序任选。[RFC 0161](0161-interface-method-overloads.md) 开放同一查找结果接口内的方法重载，并按选中契约的替换后完整签名静态匹配实现；无关接口的同名组仍不合并。

## 具体化与运行时表示

开放模板使用只参与分析的约束方法签名检查调用效果。具体化后重新绑定具体实现的方法；负编号分析签名、开放参数和接口类型不进入最终执行／布局图。原生生成继续使用普通直接调用和既有 LLVM 优化，不生成接口方法表、装箱、泛型运行时字典或动态分派，也不依赖强制内联才能调用。

静态接口契约没有值布局；CLI layout 不把它报告成可存储接口对象。具体实现仍按自身字段布局，声明实现接口不会给对象增加类型指针。[RFC 0071](0071-zero-sized-values.md) 将空 struct 及仅含零大小字段的值定义为0 B／align1，并同步处理集合存储与变体。静态分派与零大小存储是独立契约；初次实现的1 B／Rust0 B历史差距和证据保留在原专题中。

## 明确限制

动态接口值／借用、接口装箱、异构接口容器、接口变型、默认实现、静态索引器、static abstract 运算符及显式接口实现尚未开放。接口实例 setter 由 [RFC 0233](0233-interface-setters.md)、接口 init 与泛型对象初始化由 [RFC 0234](0234-interface-init-initializers.md)、静态抽象 setter 由 [RFC 0235](0235-static-abstract-interface-setters.md) 接续。接口借用返回由 [RFC 0075](0075-interface-borrow-contracts.md) 的显式来源契约接续；没有来源声明仍拒绝，不把实现方法推断出的某一来源直接冒充所有实现的共同承诺。ref 属性／索引器仍待实现。class 继承、类型参数依赖约束、new()／notnull、跨包泛型 IR 与完整增量编译继续待实现。

## 实际模块与验证

[CsvFieldConverters.sp](../../modules/TinyCsvParser/CsvFieldConverters.sp) 提供 `TinyCsvParser.Native.ICsvFieldConverter<T>`、四个默认值转换器和静态泛型 CsvFieldConversion.TryConvert。UTF-16 输入直接借用，out 初始化返回值，复用现有 Utf16Parser。该原生 API 没有恢复上游 ITypeConverter 的 Type TargetType、反射或基类契约；[CsvFieldMapping.sp](../../modules/TinyCsvParser/CsvFieldMapping.sp) 进一步组合列号 getter 与转换器，用调用者 scratch 读取 CsvRow 字段；[RFC 0073](0073-csv-entity-mapping.md)进一步提供显式工厂／setter的原生实体组合；完整上游反射映射API仍未迁移。

正例通过 C#／独立 HIR／native O0、O2 对照，负例覆盖名义身份、接口实现、约束传递、未使用模板、接收者权限、循环及歧义。拥有值轨迹检查实际分配和释放；[可复用探针](../../benchmarks/interface-constraints/README.md)通过原始转换器、共享 C# 接口路径及 Sharpest／Rust trait O0、O2 核对完整输入记录，并保存布局、实际产物和构建诊断。结果、失败、成本与验证范围放在[专题记录](../2026-12-26-接口约束与静态分派.md)，不从功能接通推导整体性能或内存目标完成。
