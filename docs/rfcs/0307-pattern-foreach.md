# RFC 0307：同步用户枚举模式

状态：已实现同步枚举模式；接口约束扩展见[RFC 0308](0308-constrained-pattern-foreach.md)，引用Current扩展见[RFC 0309](0309-reference-current-foreach.md)，扩展GetEnumerator见[RFC 0310](0310-extension-pattern-foreach.md)。对应根设计第8.3节的静态枚举器，复用普通实例调用、[元组循环头](0126-tuple-foreach.md)、[Deconstruct循环头](0129-deconstruct-foreach.md)及[统一资源清理](0237-class-disposal-and-using.md)。

## 成员形状

非接口命名class／struct可声明public实例GetEnumerator()，按值返回非接口命名枚举器；借用ref struct来源与枚举器按[RFC 0311](0311-borrowed-pattern-foreach.md)的固定字段及来源契约检查。枚举器提供public实例bool MoveNext()及显式声明的public可读实例属性Current。方法必须非泛型、没有显式参数；同名带参数重载不参与隐式枚举选择。仅有可选参数或params的方法也不当作本阶段的无参数模式。

GetEnumerator和MoveNext须各有唯一匹配形状，返回模式须为按值。Current可使用已有用户getter或Copy自动属性；字段、仅set属性、非public属性不能替代它。Current的ref／ref readonly结果按[RFC 0309](0309-reference-current-foreach.md)接通，按值借用视图／聚合结果按[RFC 0312](0312-borrowed-current-foreach.md)接通。拥有型自动属性提供的只读投影不能隐式移出，报SHP3017；需要拥有元素时，使用合法getter显式创建或转交独立结果，并继续接受函数体所有权检查。

支持普通及泛型拥有者，包括开放函数中形状已确定的Range<T>等命名类型；成员仍直接绑定到相应类型。类型参数自身的接口约束枚举由[RFC 0308](0308-constrained-pattern-foreach.md)接通；扩展GetEnumerator由[RFC 0310](0310-extension-pattern-foreach.md)接通；ref struct枚举器由[RFC 0311](0311-borrowed-pattern-foreach.md)接通；接口值枚举、继承查找、记录位置参数合成的Current、异步枚举留待后续；ref／ref readonly foreach见RFC0309；不转换到IEnumerable，也不装箱。无可用模式或不支持的结果形状报SHP3017；await沿原SHP0002拒绝，既有类型、访问权限、只读接收者和所有权诊断仍有效。

普通foreach的显式变量类型按[RFC 0313](0313-foreach-value-conversions.md)复用既有cast转换，var采用Current类型；ref／ref readonly头部仍须精确匹配。声明解构复用已有元组／Deconstruct、显式叶转换、嵌套和丢弃。数组、List、Span／ReadOnlySpan和OwnedIterator继续走既有内建遍历，其隐式借用／消费契约保持。

## 单次求值与真实存储

来源表达式只绑定一次，GetEnumerator在循环前调用一次。稳定变量、字段或其他现有可借用位置按方法接收者模式调用，不因foreach复制或消费原拥有者。无稳定位置的来源保存为私有局部，生命周期覆盖循环；嵌套接收者临时量遵守现有表达式借用和清理规则。GetEnumerator可按[RFC 0311](0311-borrowed-pattern-foreach.md)按值返回受检查的借用聚合，全部来源随枚举器保留；引用句柄返回仍拒绝，不允许未经检查的来源借用。

返回的枚举器保存为一个私有可写局部，每次MoveNext及Current均使用同一槽，不按轮次复制可变struct状态。MoveNext为false时不读取Current；为true时只读取一次，并在独立迭代作用域中初始化用户绑定，然后执行循环体。空来源仍创建一次枚举器并做第一次MoveNext判断。

可写方法／getter沿普通接收者检查；通过in／ref readonly来源调用可写GetEnumerator报SHP3006，可以显式将其声明为readonly。枚举器不含借用来源时，不额外冻结原来源到循环末尾；GetEnumerator调用之后可按原权限使用或修改来源。显式借用及其他活跃借用冲突仍由既有检查拒绝。

## 拥有元素与释放

按值Current结果可为Copy值或独立拥有值。用户迭代绑定不可重新赋值；拥有class结果的负载仍按现有拥有迭代规则可写，完整值／字段可消费一次，移动后使用拒绝。解构时沿既有头部内部快照和丢弃清理，不借用即将销毁的临时拥有元组。

正常每轮结束、continue、break和return沿普通作用域清理剩余元素。循环耗尽、break或return先结束当前轮，再清理枚举器及仍在外层私有作用域的来源临时量。枚举器是唯一class时，统一drop释放其拥有字段；实现原生IDisposable时先运行一次释放钩子。没有Dispose时仍释放class存储，不保留隐藏运行时所有者。struct释放钩子仍受RFC0237的既有拒绝限制，不能由模式形状推导完整C# IDisposable兼容。

拥有元素的自动释放是Sharpest普通局部拥有语义；C#共同执行仅用于重叠值语义，不能作为其资源行为的oracle。panic仍致命终止，不承诺展开或运行Dispose。

## 实现与可验证边界

来源绑定位于原foreach的out局部作用域；简单／解构头部提取为共用绑定，保留原始循环、类型和解构语法节点。前端生成普通HirDeclare、HirCall、HirWhile和HirBlock，没有合成用户调用语法树、新HIR／LIR指令、接口分派表或遍历堆包装。已有解释器、降低、借用检查和LLVM生成负责执行及清理。

全Copy来源／枚举器／元素可以不请求堆存储；用户自己选择class、创建拥有结果或调用分配API仍有相应成本。这只描述实现路径，不能由该子集或解释器计数推导已达到Rust运行性能、内存或编译速度目标。

必要短验证覆盖共享C#值、真实槽状态、来源副作用、泛型、Current求值次数、解构、独立拥有元素及枚举器释放顺序、只读／非法模式与移动诊断；一个release原生程序同时执行可变struct和拥有class枚举。相关旧内建遍历只做定向回归，不开展全仓、旧原生矩阵或长性能校准。实际批次与失败修正记录在[进度](../进度.md)，示例见[pattern-foreach](../../examples/pattern-foreach/README.md)。

C#模式规则参考[官方语言规范的foreach语句](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/language-specification/statements#1395-the-foreach-statement)；Sharpest当前范围及所有权差异以本RFC为准。Rust仍是性能、内存和生成代码质量的主对照。
