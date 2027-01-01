# RFC 0204：标量 List 搜索

状态：原型。在[拥有集合](0017-initialized-prefix-lists.md)上复用[单值视图搜索](0089-index-of.md)，补齐常见C#集合查询。

## 接口与相等

```csharp
List<int> values = new(16) { 3, 7, 7 };
int index = values.IndexOf(item: 7); // 1
bool found = values.Contains(7);    // true
```

支持现有整数、bool和float／double元素的List.IndexOf(item)及Contains(item)，允许单个按值位置参数或item:具名参数。IndexOf返回等值元素的最小下标；空集合或无匹配返回-1。Contains返回是否存在匹配。参数可沿已有规则进行隐式转换，接收者和item按源码顺序各求值一次；即使Count为零也求值item。调用结果可以忽略。

整数／bool使用值相等，浮点默认值相等及原生helper见 [RFC 0247](0247-floating-collections.md)：NaN与NaN相等、正负零相等。char按完整UTF-16码元比较，包括NUL和未配对代理项；bool沿已有规范0／1存储。名义IEquatable<T>的非借用Copy用户结构体搜索另见 [RFC 0267](0267-equatable-sequences.md)。范围 IndexOf 重载的后续契约见 [RFC 0270](0270-list-index-ranges.md)。当前不接受外置自定义比较器、显式方法类型实参，以及枚举、可空值本身、string或拥有元素搜索；不能以位相等冒充这些类型的C#默认相等。非法内建形状报告SHP3015，元素实参转换沿既有类型诊断。用户类型同名方法和其他接收者上的扩展方法仍沿普通绑定。

## 有效前缀与借用

只查询[0, Count)内的已初始化元素，不搜索Capacity备用区域。Clear、RemoveAt或RemoveRange后留下的旧标量不参与匹配，未初始化备用槽不读取。查询不修改Count、Capacity或任何元素，不消费集合，不复制缓冲区，不新增拥有分配或重分配。

允许从in或ref readonly集合查询。接收者形成临时只读视图，来源在item求值和搜索完成前受共享借用保护；item表达式不能通过ref修改、扩容、清空、移动或释放同一集合。活跃独占元素借用同样阻止冲突查询。该所有权限制可能拒绝C#允许的原地修改型参数表达式，不能先保存旧数据指针再接受使其失效的操作。

查询只返回int或bool，不保存来源；最后使用后可恢复修改及移动权限。字段、ref返回位置及临时拥有集合使用原有借用与清理路径。

## 中间表示与原生实现

绑定为集合有效前缀的只读Span视图，复用HirIndexOfAny的单值形式。该HIR通过ReturnsFound区分布尔结果，解释器沿独立序列模型返回首下标或存在性。Lowering只求值一次item，LirIndexOfAny的两个needle Operand引用同一已求值值；Contains随后使用已有整数>=0判断，不新增LIR搜索操作或运行时包装。

LLVM按存储类型选择有界搜索helper，浮点使用RFC0247的默认值相等，没有新对象布局、委托、比较器或BCL依赖。搜索上界来自Count，整块可读时才加载，尾部逐元素扫描；不把备用容量当作可读有效元素。已有所有权、确定赋值、借用来源和范围分析继续适用。

按值删除由 [RFC 0216](0216-list-scalar-remove.md) 接续，复用首匹配搜索和现有 RemoveAt；删除需要独占权限，不能沿用只读查询权限。

## 验证与参考

固定Roslyn4.14.0、C#12实际执行共同结果，结合独立解释器的分配／释放／重分配计数和LLVM发射。四种元素覆盖长度0至33、每个匹配位置、首匹配、缺失、空来源与备用空间；另覆盖清空／删除／重用、只读接收者、求值顺序、临时拥有值、字段、泛型外层和用户转换。负例检查非法调用形状、未赋值、已移动值及参数求值期间的来源失效。结构检查验证单次搜索及Contains结果判断。

可运行[示例](../../examples/list-search/README.md)组合四种元素及删除／清空后的有效前缀查询。官方入口为[List.IndexOf](https://learn.microsoft.com/en-us/dotnet/api/system.collections.generic.list-1.indexof?view=net-10.0)和[List.Contains](https://learn.microsoft.com/en-us/dotnet/api/system.collections.generic.list-1.contains?view=net-10.0)，共同子集以项目固定编译器实际结果为准。实际短测范围见[进度](../进度.md)；复用既有原生路径和无新增分配不替代Rust性能／内存、编译速度或完整语言验收。
