# RFC 0072：接口 getter 与 CSV 泛型列映射

状态：原型。扩展 [RFC 0070](0070-static-interface-constraints.md) 的静态接口约束，将既有实例 getter／索引器接入开放模板检查和具体化绑定；多参数、其他按值下标类型及具名实参的接口名称映射见 [RFC 0231](0231-indexer-arguments.md)。运行性能、内存和生成代码继续以 Rust 为主对照。

## 接口声明与实现

使用 C# 的 `T Value { get; }` 和 `T this[int index] { get; }` 语法。接口成员没有函数体；按值返回及原有借用返回契约保持，下标形参按 [RFC 0231](0231-indexer-arguments.md) 扩为一个或多个既有按值类型，getter 仍没有类型参数。接口实例属性支持 public／abstract／new，与既有接口方法一样默认 public。静态抽象 get 属性由 [RFC 0171](0171-static-abstract-interface-properties.md) 接续，显式声明 static abstract 并通过类型参数读取。get-only 索引器重载及具体化后保持接口契约见 [RFC 0232](0232-indexer-overloads.md)。实例 set／get-set 及自动属性写入映射由 [RFC 0233](0233-interface-setters.md) 接续；接口 init 与泛型对象初始化由 [RFC 0234](0234-interface-init-initializers.md) 接续；静态抽象 setter 由 [RFC 0235](0235-static-abstract-interface-setters.md) 接续；静态索引器、默认实现和显式接口实现仍待实现。

```csharp
interface IColumn
{
    [Sharpest.CompilerServices.ReadOnlyReceiver]
    int ColumnIndex { get; }
}

readonly struct Column : IColumn
{
    public int ColumnIndex { get; }
    public Column(int index) { ColumnIndex = index; }
}

static class Columns
{
    public static int Index<T>(in T value) where T : IColumn
        => value.ColumnIndex;
}
```

本节实例契约的实现必须为真正的 public 实例属性／索引器，返回类型、参数及模式精确匹配；普通同名字段、同名方法、internal 或 static 属性不能充当实现。既有 readonly record struct 可声明接口，位置参数生成的 public 属性参与实现匹配；泛型记录和 class 基类仍待实现。

计算 getter 的接收者默认 ref，即使属性只有 get，也允许在函数体内修改接收者。`readonly` struct／成员以及属性声明上的 ReadOnlyReceiver 使用 in；只读实现可以满足 ref 契约，反向不允许。ReadOnlyReceiver 标注在属性／索引器声明上，不放在 get 访问器上；C# 比较宿主的属性定义须允许 AttributeTargets.Property。该效果属性不代表 .NET C# 编译器会检查相同的所有权规则。

单 get 自动属性和 readonly record 的位置属性仅在属性值为 Copy 时满足按值 getter 契约。它们的既有读取语义是快照或来源的只读访问，不能隐式复制拥有对象。非 Copy 返回可通过计算 getter 构造新值，或在 ref 接收者中移动旧值并恢复拥有字段；通常需要显式写出资源转交。unmanaged 类型参数可证明 Copy，普通 T、struct 约束或接口约束本身不能证明。

## 查找、效果与具体化

方法、属性与索引器共同参与按可见名称进行的继承查找。祖先成员在菱形继承中去重，派生声明遮蔽祖先声明，无继承关系的冲突报告 SHP3042。不能按约束顺序任选成员；方法与属性同名的多约束冲突也必须拒绝。

未使用的接口实现和开放泛型函数／类型成员仍检查。模板使用仅供分析的 getter 签名，检查接收者可写性、稳定位置、参数求值次序、拥有返回和清理。具体化后重新绑定到具体 getter；自动属性恢复直接字段读取。约束分析签名与接口类型不进入最终 HIR，后端沿用普通直接调用及优化；没有新增装箱、方法表、接口对象头或运行时泛型字典。

接口方法的 ref／视图／借用聚合返回与按值借用 getter 由 [RFC 0075](0075-interface-borrow-contracts.md) 的公共来源契约接续；缺少契约仍以 SHP3040 拒绝，ref／ref readonly 属性和索引器由 [RFC 0166](0166-reference-getters-indexers.md)接续，自动属性的按值快捷实现不能匹配引用返回。不能依据某一个实现推断来源，再把该来源假定为所有实现共同承诺。已有具体 getter 的借用返回规则不因此放宽。

## 实际列映射 API

[CsvFieldMapping.sp](../../modules/TinyCsvParser/CsvFieldMapping.sp) 提供：

```csharp
public interface ICsvFieldMapping<T> : ICsvFieldConverter<T>
{
    [Sharpest.CompilerServices.ReadOnlyReceiver]
    int ColumnIndex { get; }
}

public readonly struct CsvFieldMapping<TConverter, TValue>
    : ICsvFieldMapping<TValue> where TConverter : ICsvFieldConverter<TValue>
{
    public int ColumnIndex { get; }
    public CsvFieldMapping(int columnIndex, TConverter converter);
    public bool TryConvert(ReadOnlySpan<char> input, out TValue value);
}

// 位于非泛型 static class CsvFieldMapping 中。
public static bool TryMap<TMapping, TValue>(in TMapping mapping, CsvRow row,
    Span<char> scratch, out TValue value) where TMapping : ICsvFieldMapping<TValue>;
```

构造函数接管转换器并保存列号，TryMap 经只读接口 getter 读取列号一次，用既有 CsvRow.GetSpan 取得字段，再通过继承的转换方法初始化输出。不创建转换后的中间拥有文本。内建空转换器使用零大小存储，映射对象只有 int 列号所需的4 B；有状态或拥有型转换器按实际字段布局和所有权处理。

非负缺列遵守 CsvRow 的空字段规则：非可空 Int32 转换失败并写0，可空 Int32 转换成功并写 null。此入口没有把缺列单独变为错误，也不验证表头／必需列。负列号、坏范围和 scratch 容量不足沿用行接口的 panic；配置构造本身不提前检查列号。带转义字段只写调用者 scratch 的有效前缀，其余规则与行接口相同。

读取行和 scratch 的借用只维持到调用及相关来源的最后使用。泛型值参数仍不能是 ref struct／视图类型，TValue 不能借此携带逃逸视图；拥有型输出可以由转换器构造，并由调用者管理，包括返回 false 时已经初始化的输出。转换器必须在全部正常返回路径写满 out。

这是 Sharpest 原生的类型化列映射 API，并未恢复上游反射配置、Type TargetType、动态 ICsvMapping、实体构造／成员赋值、错误聚合、流／编码或异步 API。固定上游原始 ICsvMapping 定义不在当前已保存的源码集合中，不能将本 API 称为其源码兼容迁移。显式工厂／setter的原生实体组合由[RFC 0073](0073-csv-entity-mapping.md)接续，完整上游映射API仍是后续工作。

## 验证边界

正例对照 C#、独立 HIR 和 native O0／O2；负例包括属性身份、接收者效果、未使用模板、借用返回、歧义及不支持的访问器形式。拥有返回和真实 CSV 示例加入 O0／O2、正常／强制搬迁 allocator 的资源轨迹检查。

[可复用主对照](../../benchmarks/csv-field-mapping/README.md)保存 Sharpest／Rust O0、O2 的完整输出、实际堆调用、布局、IR 及原生产物；共享 C# 源码只作值语义补充。独立 Python 读取完整输入矩阵并按固定 UTF-16／Int32 文法复核。机器码与请求量只支持各自范围的结论，不能替代运行计时、进程总内存、GC 比较、编译速度或完整语言验收。逐轮结果和失败记录见[验证专题](../2026-12-26-接口getter与CSV列映射.md)。
