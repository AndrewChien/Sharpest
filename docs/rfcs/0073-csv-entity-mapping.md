# RFC 0073：可组合 CSV 实体映射

状态：原型。接续[RFC 0072](0072-interface-getters-field-mapping.md)的列号／转换接口，使用既有泛型、静态接口分派、out初始化及Result语义完成整行到实体的调用。没有新增语言语法。

## 声明与组合

[CsvEntityMapping.sp](../../modules/TinyCsvParser/CsvEntityMapping.sp)定义三个只读接收者接口：

```csharp
public interface ICsvEntityFactory<TEntity> { TEntity Create(); }
public interface ICsvMemberSetter<TEntity,TValue> { void Set(ref TEntity entity,TValue value); }
public interface ICsvEntityMapping<TEntity>
{
    bool TryMap(CsvRow row,Span<char> scratch,out TEntity entity,out int failedColumn);
}
```

实际源码的每个接口方法都标注`Sharpest.CompilerServices.ReadOnlyReceiver`。工厂、转换器及setter都必须提供匹配的public实例实现；readonly struct自动具有只读接收者。`TEntity`、`TValue`沿用既有泛型值域，不能是借用视图或ref struct；接口约束也不证明Copy。

`CsvEntitySeed<TFactory,TEntity>`保存工厂并创建完整有效实体；`CsvEntityField<TPrevious,TMapping,TSetter,TEntity,TValue>`保存前一阶段、列映射及setter，支持继续组合。它先执行前一阶段，再读取当前列号一次，用`row.GetSpan(column,scratch)`借用字段并转换，最后将转换值交给setter。阶段数量没有固定二列／三列API限制，但仍受现有泛型结构和具体化预算约束。

`CsvEntityMapping<TEntity>`提供三个静态泛型入口：

- `Start(factory)`接管工厂，返回种子阶段。
- `Append(previous,mapping,setter)`接管三个配置值并返回新阶段；该便捷入口接受`CsvFieldMapping<TConverter,TValue>`，从参数形状推断全部方法类型实参。自定义`ICsvFieldMapping<TValue>`可直接构造通用`CsvEntityField`。
- `Map(in mapping,row,scratch)`返回`Sharpest.Result<TEntity,CsvEntityMappingError>`，从mapping参数推断具体映射类型。

```csharp
var seed = CsvEntityMapping<Person>.Start(new PersonFactory());
var mapping = CsvEntityMapping<Person>.Append(seed,
    new CsvFieldMapping<Int32FieldConverter,int>(0,new()),new IdSetter());
var result = CsvEntityMapping<Person>.Map(in mapping,row,scratch);
```

实体、工厂和setter由应用声明。工厂显式构造所有拥有字段，不要求`new()`、反射或隐藏的default初始化。配置是否Copy由其真实字段决定：空工厂／setter不占值存储，包含拥有状态的配置在Start／Append时转移；Map借用配置，因此同一配置可跨记录复用。

## 正常返回、错误与拥有资源

提供的种子成功创建实体并将failedColumn写为-1。每个字段阶段按追加顺序执行；前一阶段失败时立即传播，不读取之后的列号，不调用之后的转换器或setter。当前字段转换失败时保存该次读取的列号，不调用当前setter。重复列号和重复setter合法，后写值遵守普通赋值的旧拥有值释放规则。

低层`TryMap`的true和false正常返回都保证entity完整有效。false可能输出已赋值的实体前缀；调用者取得其所有权，必须按既有规则管理。这不是回滚接口。转换器即使返回false也必须初始化out；失败产生的拥有值由该字段阶段释放。

高层`Map`只在成功时将实体转交Result.Ok。失败时释放已经构造的实体及前缀拥有资源，返回Copy的`CsvEntityMappingError(RecordIndex,LineNumber,ColumnIndex)`。该错误只保存位置，不创建错误文本，也不回滚工厂／转换器／setter已发生的其他效果。用户自定义映射同样需要遵守完整out和错误列契约。

非负缺列仍按空字段转换：可空Int32可以成功得到null，非可空Int32失败；没有额外的必需列或表头验证。负列号、坏范围和不足scratch沿用既有panic。panic保持当前终止契约，不承诺资源展开；可恢复转换失败通过Result报告。

各阶段复用调用者scratch，转换结果必须独立于该借用。使用Utf16String等拥有值时由转换器显式复制，结果可保存到集合并跨读取器前进／Reset。临时字段视图不能被普通泛型实体或setter偷渡保存。

## 表示与验证

全部接口调用在本次编译内具体化并绑定具体实现；无动态接口值、装箱、方法表或泛型字典。生成代码是否内联仍交给优化器。字段配置按实际字段布局，空工厂／setter沿用零大小存储，实体和Result按既有布局规则处理。

[完整示例](../../examples/csv-entity-mapping/README.md)组合Int32、bool和拥有UTF-16字段，在完整同步读取中保留成功实体、检查失败位置，并在Reset后继续读取保存的字段。测试包含C#值语义、HIR、native O0／O2、失败短路、scratch复用、错误位置、拥有输出、覆盖及拥有配置转交；真实堆轨迹纳入四种原生资源配置。

[Rust主对照](../../benchmarks/csv-entity-mapping/README.md)比较同一两字段Copy实体、完整错误位置、两种映射顺序、完整行模式、配置布局、实际堆请求及实际原生产物。C#的Result仅为值语义适配，不模拟所有权、布局或GC成本。本轮Copy探针不替代拥有实体的Rust总内存和运行成本验收。

## 迁移边界

这是Sharpest原生的显式工厂／setter组合API。固定上游原始ICsvMapping／CsvMapping定义仍未保存，不能宣称逐API迁移或整个包兼容。原始反射配置、lambda／表达式树、动态注册、自动表头绑定、错误聚合、流／编码及异步API继续实现；完整TinyCsvParser和E08仍未完成。接口借用来源契约独立推进，未因实体映射而放宽。
