# Sharpest

**面向 .NET 开发者的原生编程语言，以 C# 语法追求 Rust 级运行性能与内存占用。**

Sharpest 使用 `.sp` 源文件，通过静态所有权、借用与确定性释放管理资源，借助 LLVM 生成原生机器码。它是一门独立语言，尽量复用 C# 的表面语法；迁移已有代码时，仍需处理所有权、类型和标准库的语义差异。

[快速开始](#快速开始) · [使用指南](docs/使用指南.md) · [设计方案](Sharpest-完整设计方案.md) · [文档](docs/README.md) · [实现进度](docs/进度.md)

## 为什么是 C# ？

C# 是一门优雅的、符合人类逻辑的、通俗易懂的 **人用语言**，Rust 是一门最终产物符合通用追求目标的语言，Sharpest 是 **面向人类交互的、同时具备高性能和安全性的结合产物**。

Sharpest 的设计哲学是 **前端必须契合人类自然逻辑，后端追求高性能和尽量快的编译** ，所以未来 Sharpest 的语法可能不会一直是 C# 的样子，语义和底层实现也可能逐渐脱离 Rust 的影子（但就目前而已，这两者是最好选择）。

## 项目状态

Sharpest 目前处于早期原型阶段，原生目标为 **Windows x64**。现有编译链为 `.sp → Roslyn 解析 → 自有语义分析 / HIR → CFG / LIR → LLVM → 原生 EXE / DLL`。编译器宿主使用 .NET （后续将自举），生成的原生程序不依赖 CLR。

当前已支持[8／16 位整数](docs/rfcs/0209-small-integers.md)、[32 位无符号整数 uint](docs/rfcs/0241-uint32.md)、[64 位有符号整数 long](docs/rfcs/0242-int64.md)、[64 位无符号整数 ulong](docs/rfcs/0243-uint64.md)、[目标位宽整数 nint／nuint](docs/rfcs/0244-native-integers.md)、[float／double 浮点基础](docs/rfcs/0245-floating-point.md)（含[浮点模式匹配](docs/rfcs/0246-floating-patterns.md)、[集合搜索／序列相等](docs/rfcs/0247-floating-collections.md)、[基础数学 API](docs/rfcs/0248-floating-math.md)、[相邻可表示值](docs/rfcs/0253-floating-step.md)与[原始位转换](docs/rfcs/0255-floating-bit-conversions.md)）、[整数 Math API](docs/rfcs/0214-integer-math.md)（含[商／余数联合计算](docs/rfcs/0215-integer-divrem.md)与[数值 Clamp](docs/rfcs/0249-numeric-clamp.md)）、[整数位统计／旋转／二次幂](docs/rfcs/0256-integer-bit-operations.md)及[窄底层枚举与关系模式](docs/rfcs/0210-small-enum-underlying-types.md)、[sizeof 与词法 unsafe 上下文](docs/rfcs/0211-sizeof-and-unsafe-contexts.md)、[跨文件 partial 类型](docs/rfcs/0212-partial-types.md)（含[只读位置记录](docs/rfcs/0213-partial-records.md)与[partial方法](docs/rfcs/0319-partial-methods.md)）、[普通／全局命名空间导入](docs/rfcs/0208-namespace-import-targets.md)与[命名空间／类型别名](docs/rfcs/0206-using-aliases.md)、[普通／全局静态导入](docs/rfcs/0207-using-static.md)、[编译期 nameof](docs/rfcs/0201-nameof-expressions.md)、[switch 结果类型与转换](docs/rfcs/0187-switch-conversions.md)（含[switch 实参重载选择](docs/rfcs/0188-switch-overloads.md)）、[条件表达式公共类型与转换](docs/rfcs/0185-conditional-conversions.md)（含[条件实参重载选择](docs/rfcs/0186-conditional-overloads.md)）、[可空值 GetValueOrDefault](docs/rfcs/0184-nullable-get-value-or-default.md)、[可空合并的隐式转换](docs/rfcs/0183-coalesce-conversions.md)、[内建无符号右移 >>>／>>>=](docs/rfcs/0182-unsigned-right-shift.md)、[内建 checked 算术与溢出上下文](docs/rfcs/0180-checked-arithmetic.md)（含[用户 checked 运算符与转换](docs/rfcs/0181-user-checked-operators.md)）、[用户隐式／显式转换](docs/rfcs/0174-user-defined-conversions.md)（含[静态抽象接口转换](docs/rfcs/0175-static-abstract-interface-conversions.md)）、[用户一元／二元运算符](docs/rfcs/0172-user-defined-operators.md)（含[可空提升](docs/rfcs/0176-lifted-user-operators.md)、[复合赋值](docs/rfcs/0177-user-compound-assignments.md)、[前后置增减](docs/rfcs/0178-user-increment-operators.md)与[真假判断／短路逻辑](docs/rfcs/0179-user-logical-operators.md)）、静态函数与[无捕获局部函数](docs/rfcs/0203-noncapturing-local-functions.md)、无捕获单播委托与 lambda（含 Func／Action／Predicate／Converter／Comparison、static 方法组、[方法组实参签名筛选](docs/rfcs/0189-method-group-arguments.md)、[方法组泛型输出推断](docs/rfcs/0193-method-group-output-inference.md)、[显式返回 lambda 实参](docs/rfcs/0190-explicit-lambda-arguments.md)、[lambda 自然结果筛选](docs/rfcs/0191-lambda-result-arguments.md)、[lambda 泛型推断](docs/rfcs/0192-lambda-generic-inference.md)、[引用 lambda 推断](docs/rfcs/0194-reference-lambda-inference.md)、[自然 lambda 局部变量](docs/rfcs/0195-natural-lambda-locals.md)、[自然方法组局部变量](docs/rfcs/0196-natural-method-group-locals.md)、[自然函数类型实参](docs/rfcs/0197-natural-function-arguments.md)、[自然引用参数委托](docs/rfcs/0198-natural-reference-delegates.md)、[自然可选参数委托](docs/rfcs/0199-natural-optional-delegates.md)与[无捕获匿名方法](docs/rfcs/0200-anonymous-methods.md)）、用户方法及 class／struct 构造的具名／可选实参、[params 参数数组](docs/rfcs/0257-parameter-arrays.md)和 in/ref/out 参数（含[scoped 参数](docs/rfcs/0258-scoped-parameters.md)和[scoped 局部](docs/rfcs/0259-scoped-locals.md)）、[普通与泛型方法重载](docs/rfcs/0159-generic-method-overloads.md)（含[只读记录方法](docs/rfcs/0164-record-method-overloads.md)与[显式位置解构](docs/rfcs/0165-explicit-record-deconstruct.md)）、[源码扩展方法重载](docs/rfcs/0160-extension-method-overloads.md)、[构造重载的类型转换与泛型绑定](docs/rfcs/0155-constructor-overload-conversions.md)（含[元组字面量实参](docs/rfcs/0156-constructor-tuple-arguments.md)）、[同类型 this 构造链](docs/rfcs/0157-this-constructor-chains.md)、受限静态／实例泛型方法（含[泛型无参构造](docs/rfcs/0202-generic-construction.md)、[数组与 Span 视图转换推断](docs/rfcs/0168-span-call-inference.md)与[数值实参推断](docs/rfcs/0254-numeric-call-inference.md)）、用户泛型 class／struct、[接口方法重载与静态分派](docs/rfcs/0161-interface-method-overloads.md)（含[泛型接口方法](docs/rfcs/0169-generic-interface-methods.md)、[static abstract 方法](docs/rfcs/0170-static-abstract-interface-methods.md)、[只读属性](docs/rfcs/0171-static-abstract-interface-properties.md)与[静态抽象运算符](docs/rfcs/0173-static-abstract-interface-operators.md)、getter 约束与显式借用来源契约）、直接实例方法与控制流、out 初始化（含内联声明与丢弃）、Copy / 拥有型 struct 及显式构造/只读成员、静态按值只读属性、[引用返回属性与索引器](docs/rfcs/0166-reference-getters-indexers.md)（含[集合元素引用返回](docs/rfcs/0167-element-reference-returns.md)）、只读位置记录（含泛型、拥有成员与默认参数，以及[闭合 Copy 记录自动 IEquatable 契约](docs/rfcs/0279-record-equatable-contract.md)）、显式可空值、唯一 class（含显式构造、仅 get、get/set 与 get/init 自动属性，支持实例字段／自动属性声明初值）、数组（含锯齿拥有数组、Copy 元素范围复制与从末尾索引）、借用视图（含安全 stackalloc 栈缓冲区、独立空值、Span 范围访问、可保存的 [Index／Range](docs/rfcs/0296-index-range-values.md)、[数组位置窗口与具名切片](docs/rfcs/0298-array-span-windows.md) 与 Copy 元素 ToArray/CopyTo/TryCopyTo、可写视图 Fill/Clear 与支持拥有元素的 Reverse、标量 SequenceEqual/IndexOf/IndexOfAny，含[三值／值集合搜索](docs/rfcs/0260-index-of-any-overloads.md)、[IEquatable 元素搜索与序列相等](docs/rfcs/0267-equatable-sequences.md)、[Span 前后缀判断](docs/rfcs/0292-span-affixes.md)、[连续子序列搜索](docs/rfcs/0293-span-sequence-search.md)、[Span 字典序比较](docs/rfcs/0294-sequence-compare.md)、[Span 首尾裁剪](docs/rfcs/0295-span-trim.md)、[字符分割到范围缓冲区](docs/rfcs/0297-span-split-ranges.md)、[Contains 与反向搜索](docs/rfcs/0268-reverse-sequence-search.md)、[反向多候选搜索](docs/rfcs/0269-last-index-of-any.md)、[List 范围搜索](docs/rfcs/0270-list-index-ranges.md)、[默认顺序二分搜索](docs/rfcs/0261-binary-search.md)（含[结构体 IComparer 自定义查询](docs/rfcs/0264-comparer-binary-search.md)与[List 范围二分搜索](docs/rfcs/0271-list-binary-search-ranges.md)）与[标量原地排序](docs/rfcs/0262-scalar-sort.md)与[List 范围排序](docs/rfcs/0272-list-sort-ranges.md)，含[Comparison 与 Copy 元素排序](docs/rfcs/0263-comparison-sort.md)及[结构体 IComparer 排序](docs/rfcs/0265-comparer-sort.md)，并支持[IComparable 元素默认排序与查询](docs/rfcs/0266-comparable-sequences.md)）与受限 readonly ref struct、内建集合（含[Array.Empty 空数组工厂](docs/rfcs/0273-array-empty.md)、[Array.Reverse 原地反转](docs/rfcs/0274-array-reverse.md)、[Array.Fill 原地填充](docs/rfcs/0280-array-fill.md)、[Array.Clear 默认值清空](docs/rfcs/0281-array-clear.md)、[Array.Sort 单数组排序](docs/rfcs/0275-array-sort.md)、[Array.BinarySearch 默认查询](docs/rfcs/0276-array-binary-search.md)（含[枚举默认顺序](docs/rfcs/0277-enum-default-order.md)）、[Array.IndexOf／LastIndexOf 首末匹配](docs/rfcs/0278-array-index-search.md)、[Array 只读谓词查询](docs/rfcs/0282-array-predicate-queries.md)、[Array.ConvertAll 保序转换](docs/rfcs/0283-array-convert-all.md)、[Array.FindAll 保序筛选](docs/rfcs/0284-array-find-all.md)、[Array.ForEach 按序遍历](docs/rfcs/0285-array-for-each.md)、[Array.Copy 重叠安全复制](docs/rfcs/0287-array-copy.md)、[连续来源构造与对象初始化](docs/rfcs/0291-list-construction.md)、容量预留、[Capacity 精确设置](docs/rfcs/0290-list-capacity-setter.md)、[显式收缩容量](docs/rfcs/0288-list-trim-excess.md)、清空复用、原位有序删除、[原位反转](docs/rfcs/0222-list-reverse.md)、[标量元素搜索](docs/rfcs/0204-list-scalar-search.md)、[按值删除](docs/rfcs/0216-list-scalar-remove.md)、[谓词批量删除](docs/rfcs/0217-list-remove-all.md)、[只读谓词查询](docs/rfcs/0218-list-predicate-queries.md)（含[取值与反向查找](docs/rfcs/0219-list-find-and-reverse-queries.md)、[保序独立过滤](docs/rfcs/0220-list-find-all.md)）、[保序类型转换](docs/rfcs/0221-list-convert-all.md)、[ForEach 按序遍历](docs/rfcs/0286-list-for-each.md)和 Copy 元素 [GetRange 独立范围副本](docs/rfcs/0289-list-get-range.md)／ToArray／[CopyTo](docs/rfcs/0223-list-copy-to.md)）、Option / Result、模式匹配（含[隐式 Deconstruct 重载](docs/rfcs/0162-deconstruct-overloads.md)与[列表 Slice 重载](docs/rfcs/0163-list-slice-overloads.md)）、UTF-16 char 码元/只读输入和 UTF-8 字符串、基础插值及显式严格 UTF-8／UTF-16 转换（独立拥有数组或调用者 Span 输出）等受限子集。完整 C# / BCL 兼容、通用泛型、异常、异步、多平台和完整安全评审仍待完成；详见[当前语言范围与迁移差异](docs/使用指南.md#当前语言范围与迁移差异)。

原生 DLL 支持已实现的整数、char 与 float／double 标量参数和返回值（另可返回 void），并可接收宿主提供的只读与可写数值缓冲区，以及上述数值类型的 out 复制输出。多结果协议与调用示例见[数值输出](examples/numeric-outputs/README.md)。标量映射与调用示例见[数值导出](examples/numeric-exports/README.md)。视图在调用前检查形状，除全部为只读 byte／char 的既有接口外，还检查全部视图范围回绕及可写重叠；浮点与宽整数见[数值缓冲区](examples/numeric-buffers/README.md)，其他示例和契约见[外部缓冲区转码](examples/utf-transcode-buffer/README.md)和[整数批处理](examples/int32-buffer/README.md)。

**完整性能、内存和编译速度目标尚未验收。** Rust 始终是运行性能、内存占用和生成代码质量的主对照，.NET JIT / NativeAOT 仅作补充比较。当前主线使用所有权与确定性释放，GC 或混合策略可经设计评审和实测后引入。

元组数组支持[仅元素名称不同的转换](docs/rfcs/0224-tuple-array-identity.md)，涵盖移动、in／ref／out、数组视图及 CopyTo 目标，保留原缓冲区和借用规则。支持[丢弃赋值](docs/rfcs/0225-discard-assignments.md) `_ = expression`，保留右侧效果、拥有值移动与表达式结束时清理。

自定义属性和用户索引器支持[用户 setter 函数体](docs/rfcs/0226-property-setter-bodies.md)与简单赋值，包含 set-only、静态属性和泛型类型；也可作为[属性／索引器解构目标](docs/rfcs/0236-property-deconstruction-targets.md)，保持全部目标先选定、全部转换先完成再顺序写入。可读的 Copy 属性另支持[复合赋值与前后置增减](docs/rfcs/0227-copy-property-updates.md)，保持单次目标求值与结果快照。显式 T? 属性还支持[空值合并赋值](docs/rfcs/0229-property-coalescing-assignment.md)，getter 只调用一次，仅空分支执行右侧和 setter；拥有结果只能整体丢弃。拥有值移交后只允许丢弃普通赋值结果；[对象初始化器](docs/rfcs/0228-property-object-initializers.md)支持字段、自动属性与用户 setter 的顺序混合及索引初始化，调用 setter 前须补齐必需拥有字段。用户属性和索引器另支持[init 函数体](docs/rfcs/0230-init-accessor-bodies.md)，可在初始化阶段调用并写本类型的 readonly 字段，拥有覆盖沿用资源清理规则；初始化写权限不传给别名或普通方法。索引器还支持[多参数、具名实参与现有按值类型](docs/rfcs/0231-indexer-arguments.md)，保持源码求值顺序；读取后更新要求 Copy 下标。同一类型可按下标类型或数量声明[重载索引器](docs/rfcs/0232-indexer-overloads.md)，先选声明再检查访问器，泛型与接口调用保持已选契约。接口属性与索引器另支持[实例 setter](docs/rfcs/0233-interface-setters.md)，泛型写入可映射自动属性或自定义访问器，保持所有权及结果快照。[接口 init 与泛型对象初始化](docs/rfcs/0234-interface-init-initializers.md)允许受构造约束的 new T 初始化接口 set/init 属性与索引器，保留初始化阶段权限及原有构造／清理规则。[静态抽象接口 setter](docs/rfcs/0235-static-abstract-interface-setters.md)允许经类型参数写入 public static 用户属性，并沿原有规则处理 Copy 更新、??= 与拥有参数转交。拥有类型的其他复合更新等边界见 RFC。

原生 class 资源可实现 [System.IDisposable](docs/rfcs/0237-class-disposal-and-using.md)，在自动 drop 时先运行用户钩子，再清理拥有字段；显式 Dispose 消费资源，using 声明／语句复用同一释放机制。支持泛型约束、可空 class 及[直接条件释放](docs/rfcs/0238-conditional-disposal.md) resource?.Dispose()；调用后原位置视为已消费。struct 钩子和 await using 尚未开放，见[资源示例](examples/class-disposal/README.md)。

支持[同步用户枚举模式](docs/rfcs/0307-pattern-foreach.md)：foreach可直接调用用户类型的GetEnumerator／MoveNext／Current，支持值类型枚举器、按值拥有结果及声明解构。普通循环清理覆盖提前退出和class枚举器释放；支持[接口约束的泛型枚举](docs/rfcs/0308-constrained-pattern-foreach.md)，将来源、枚举器及Current泛型结果按已选契约静态具体化。支持[引用Current及ref／ref readonly遍历](docs/rfcs/0309-reference-current-foreach.md)，引用结果沿现有借用与清理规则使用。支持[扩展GetEnumerator](docs/rfcs/0310-extension-pattern-foreach.md)，无需修改来源类型即可通过按值或this in入口遍历。支持[借用ref struct枚举器](docs/rfcs/0311-borrowed-pattern-foreach.md)，固定只读借用字段并允许推进Copy游标状态，保留来源所有权；[借用Current](docs/rfcs/0312-borrowed-current-foreach.md)可按值返回切片或借用聚合，用于[窗口遍历](examples/window-pattern-foreach/README.md)。普通显式类型头部支持[foreach值转换](docs/rfcs/0313-foreach-value-conversions.md)，复用已有数值、可空和用户转换。集合表达式支持[静态用户枚举展开](docs/rfcs/0314-pattern-collection-spreads.md)，可生成数组或精确容量List，沿用泛型、借用和拥有转交规则，见[示例](examples/pattern-collection-spreads/README.md)。List构造也支持[静态用户枚举来源](docs/rfcs/0315-pattern-list-construction.md)，保持元素身份、单次枚举与原有按需增长，见[构造示例](examples/pattern-list-construction/README.md)。也可用[AddRange静态枚举追加](docs/rfcs/0316-pattern-list-add-range.md)直接转交同类型元素到已有List，目标借用保护覆盖来源求值与枚举，见[追加示例](examples/pattern-list-add-range/README.md)。也支持[InsertRange静态枚举插入](docs/rfcs/0317-pattern-list-insert-range.md)，单次枚举后原地调整新增段与原后缀，支持拥有元素且无中间目标缓冲区，见[插入示例](examples/pattern-list-insert-range/README.md)。接口值枚举尚未开放，见[基本示例](examples/pattern-foreach/README.md)及[泛型示例](examples/constrained-pattern-foreach/README.md)。

集合也支持[显式消费迭代器来源](docs/rfcs/0318-consuming-collection-sources.md)：数组／List的展开，以及List构造、AddRange、InsertRange可直接消费OwnedIterator<T>。使用IntoIter明确转交已有拥有元素，按已知剩余长度预留目标容量，耗尽后释放来源缓冲区，见[消费示例](examples/consuming-collections/README.md)。

支持[同步文件字节读写](docs/rfcs/0330-file-bytes.md)：File.ReadAllBytes／WriteAllBytes可直接处理原生磁盘文件，TryReadAllBytes／TryWriteAllBytes支持正常失败返回，路径及输入只读借用；见[文件复制示例](examples/file-bytes/README.md)。另支持[同步FileStream](docs/rfcs/0331-synchronous-file-streams.md)的Span读写、64位定位、追加边界及using释放，可用[固定栈窗口流式复制](examples/file-stream/README.md)避免保留完整文件数组。文本文件可用[ReadAllText／WriteAllText](docs/rfcs/0332-utf8-file-text.md)进行严格UTF-8读写，支持开头BOM处理与Try失败返回，见[文本示例](examples/file-text/README.md)。

[同步StreamReader](docs/rfcs/0333-synchronous-stream-reader.md)可用ReadLine／TryReadLine按行处理UTF-8文件，区分空行、EOF和错误，支持跨块换行与多字节字符；ReadToEnd／TryReadToEnd可保留原始换行并读取剩余文本，见[完整读取示例](examples/stream-reader-to-end/README.md)；按行读取使用固定窗口及可复用长行工作区，见[按行文件示例](examples/stream-reader/README.md)。[同步StreamWriter](docs/rfcs/0334-synchronous-stream-writer.md)提供UTF-8缓冲Write／WriteLine、显式刷新及正常释放时刷新，支持创建／追加和Try入口，见[缓冲写入示例](examples/stream-writer/README.md)。

支持[BinaryPrimitives字节序操作](docs/rfcs/0328-binary-primitives.md)：现有整数、原生整数和浮点类型可在byte视图上进行大小端读写、Try读写及标量字节反转，保持浮点原始位模式与窗口范围，见[协议字节示例](examples/binary-primitives/README.md)。

支持[标量原生库导入](docs/rfcs/0320-native-scalar-imports.md)：使用DllImport与static extern直接调用Windows x64的C／Rust DLL，按值数值签名经导入表调用，调用点需要unsafe；支持解释执行及EXE／DLL构建，见[示例](examples/native-imports/README.md)。另支持[标量in/ref/out借用](docs/rfcs/0321-native-scalar-borrows.md)，在同步调用期间直接读取／修改调用者的数值位置，见[Rust引用示例](examples/native-references/README.md)。另支持[数值缓冲区导入](docs/rfcs/0322-native-buffer-imports.md)，Span默认按数据指针和元素数量直接批量调用，也可用[显式LPArray属性仅传地址](docs/rfcs/0329-native-pointer-buffers.md)，见[Rust缓冲区示例](examples/native-buffers/README.md)。

原生边界也支持[整数底层枚举](docs/rfcs/0323-native-enum-abi.md)的按值、输出及视图，保持底层宽度和未命名值，见[Rust枚举示例](examples/native-enums/README.md)。数值／枚举也支持[原生in/ref导出](docs/rfcs/0324-native-reference-exports.md)，同步直接借用宿主存储，统一检查地址、对齐与字节重叠；out保持顺序复制，见[Rust宿主示例](examples/reference-exports/README.md)。[显式Sequential结构](docs/rfcs/0325-sequential-native-struct-exports.md)可通过in/ref/out及Span导出，支持自然对齐的数值／枚举字段与嵌套结构，见[结构互操作示例](examples/native-structs/README.md)。也支持[结构引用与缓冲区导入](docs/rfcs/0326-sequential-native-struct-imports.md)，保持嵌套字段及切片地址关系，见[Rust结构导入示例](examples/native-struct-imports/README.md)。另支持[结构按值参数与返回](docs/rfcs/0327-native-struct-values.md)，按Windows x64 ABI区分整数载体、独立调用方副本及隐藏结果缓冲区，见[按值互操作示例](examples/native-struct-values/README.md)。

## 设计目标

四项目标按以下优先级推进：

1. **运行性能**：达到 Rust 级别，以相同任务和安全语义下的实测为准。
2. **内存占用**：达到 Rust 级别，计量布局、分配、存活内存和运行依赖。
3. **迁移体验**：尽量沿用现有 C# 语法，减少源码改动，并明确语义差异。
4. **编译速度**：减少重复分析、代码生成与链接开销，缩短构建等待。

具体设计、取舍与验收标准见[完整设计方案](Sharpest-完整设计方案.md)。

## 代码示例

以下程序来自 [examples/arithmetic/Program.sp](examples/arithmetic/Program.sp)：

```csharp
static class Program
{
    static int Square(int value) => value * value;

    static int Main()
    {
        int sum = 0;
        for (int i = 1; i <= 5; i++)
        {
            sum += Square(i);
        }
        return sum;
    }
}
```

Sharpest 源码后缀为 **`.sp`**；代码块使用 C# 高亮。当前示例通过 `Main` 返回计算结果：参考执行器打印 `55`，原生程序以 `55` 作为退出码。

## 快速开始

需要以下环境：

- Windows x64。
- [.NET SDK 10.0.302](global.json)。编译器固定 SDK 版本。
- MSVC x64 C++ 构建工具与 Windows 10/11 SDK，用于原生链接。

Roslyn 与 LLVM 通过 NuGet 依赖恢复，编译 Sharpest 程序无需另装 Clang 或 Rust。Rust互操作测试及Rust基准另需可用的rustc。自定义链接器、SDK 和运行库路径见[使用指南](docs/使用指南.md#环境与构建)。

从仓库根目录执行：

```powershell
# 还原依赖并构建编译器
dotnet restore Sharpest.sln --locked-mode
dotnet build Sharpest.sln -c Release --no-restore

# 检查 .sp 源码
dotnet run --project src/Sharpest.Cli -c Release --no-build -- check examples/arithmetic/Program.sp

# 参考执行器打印 55，命令正常退出
dotnet run --project src/Sharpest.Cli -c Release --no-build -- interpret examples/arithmetic/Program.sp

# 编译并运行原生示例；该示例成功时退出码为 0
dotnet run --project src/Sharpest.Cli -c Release --no-build -- run examples/control-flow/Program.sp --profile release
```

`-c Release` 选择编译器宿主的构建配置；`--profile release` 为生成的 Sharpest 程序启用 LLVM O2 优化。两者用途不同。

创建自己的控制台项目后，可以在项目目录中直接检查和运行。先保存编译器 DLL 的绝对路径，切换目录后仍可使用：

```powershell
$sharpest = (Resolve-Path src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll).Path
dotnet $sharpest new console -n Hello -o artifacts/hello
Push-Location artifacts/hello
dotnet $sharpest check
dotnet $sharpest run --profile release
Pop-Location
```

## 命令行

通过 `dotnet run --project src/Sharpest.Cli -c Release --no-build -- <命令>` 调用：

| 命令 | 用途 |
| --- | --- |
| `new console [-n name] [-o directory]` | 创建包含 Program.sp 的控制台项目 |
| `check <file.sp> [more.sp ...]` | 检查语法、类型、控制流与所有权 |
| `interpret <file.sp> [more.sp ...]` | 使用独立 HIR 参考执行器运行并打印结果 |
| `emit-llvm <file.sp> [more.sp ...]` | 输出前端生成的 LLVM IR |
| `layout <file.sp> [more.sp ...]` | 查看支持类型的布局 |
| `build <file.sp> [more.sp ...]` | 生成原生 EXE、LLVM IR 快照和 COFF 对象文件 |
| `build-library <file.sp> [more.sp ...] --export name=Full.Type.Method` | 生成带显式 C ABI 导出的原生 DLL |
| `run <file.sp> [more.sp ...]` | 编译并运行原生程序 |
| `--help` | 查看参数与选项 |

也可以将源码列表替换为单个 `.spproj` 项目，例如 `sharpest build examples/projects/console/Hello.spproj`；项目集中声明源码、目标类型和原生导出，默认输出到项目目录的 `bin/<profile>/`。省略源码或项目输入时，这些命令只选择当前目录顶层唯一的 `.spproj`；存在多个项目时须显式指定。`new console` 默认在当前目录创建项目，并保留已有 `.gitignore`；目标文件冲突会报错。格式与边界见[基础项目文件](docs/rfcs/0299-basic-project-files.md)、[项目创建与发现](docs/rfcs/0305-project-creation-and-discovery.md)及[项目示例](examples/projects/README.md)。

可执行程序支持[同步顶层语句](docs/rfcs/0306-top-level-statements.md)：直接在 `.sp` 中写 `Console.WriteLine("Hello");` 等语句，无须声明 `Program/Main`，可使用隐式 `args` 和现有局部函数，见[示例](examples/top-level/README.md)。有数值返回的入口仍须覆盖所有正常返回路径；异步和库中的顶层语句尚不支持。显式入口支持 `static int/void Main(string[] args)`；`run` 与 `interpret` 用 `--` 透传目标参数，例如 `sharpest interpret examples/command-line/Program.sp -- --byte-length "A中😀"`。参数采用现有拥有数组和 UTF-8 字符串语义，详见[命令行参数示例](examples/command-line/README.md)与[RFC 0300](docs/rfcs/0300-command-line-arguments.md)。

原生文本输出支持 `System.Console.Write(string)`、`WriteLine(string)` 和 `WriteLine()`：只读借用已有字符串，重定向时输出无BOM UTF-8，Windows控制台处理Unicode。另支持int／uint／long／ulong／bool／char重载，标量格式化复用固定栈字节区，详见[标量示例](examples/console-scalars/README.md)与[RFC 0302](docs/rfcs/0302-console-scalar-output.md)；字符串及平台输出契约见[RFC 0301](docs/rfcs/0301-console-output.md)。`Console.Out / Console.Error` 支持分别写标准输出和标准错误，返回可保存和复制的 `Sharpest.IO.ConsoleWriter` 句柄；类型兼容边界见[RFC 0303](docs/rfcs/0303-console-error-streams.md)与[标准流示例](examples/console-streams/README.md)。`Console.ReadLine()` 支持同步按行输入，返回拥有型 `string?`，区分空行和 EOF；重定向输入为严格 UTF-8，见[输入示例](examples/console-input/README.md)及[RFC 0304](docs/rfcs/0304-console-line-input.md)。

构建与运行支持 `--profile dev|release` 和 `-o <输出路径>`。`build`、`build-library`、`run` 可通过 `--cache-dir <目录>` 启用[原生对象缓存](docs/原生对象缓存.md)，默认禁用，前端和安全检查仍每次执行。多文件输入、库导出和各语言特性示例见[使用指南](docs/使用指南.md#命令与示例)。

## 文档

| 文档 | 内容 |
| --- | --- |
| [完整设计方案](Sharpest-完整设计方案.md) | 语言定位、内存与类型系统、编译器架构、路线与验收标准 |
| [文档目录](docs/README.md) | 使用、设计、实现与实验资料入口 |
| [使用指南](docs/使用指南.md) | 环境配置、详细命令、语言范围与迁移差异 |
| [RFC](docs/rfcs/) | 各特性的语义契约、支持范围与决策 |
| [源码库](lib/README.md) | `.sp` 库的使用方法 |
| [基准说明](benchmarks/README.md) | Rust 主对照、.NET 补充比较与实验方法 |
| [实现进度](docs/进度.md) / [历史成果归档](docs/历史成果归档.md) | 阶段成果、验证批次、失败实验与已知差距 |

## 项目结构

```text
src/          编译器、CLI、所有权分析与资源轨迹
lib/          Sharpest .sp 源码库
modules/      已迁移的第三方 .sp 模块
third_party/  固定提交的上游源码、许可证与指纹
examples/     可编译运行的语言示例
tests/        语义、诊断、差分、资源与原生测试
benchmarks/   对照工程、基准输入与分析报告
eng/          构建、验证与基准脚本
docs/         使用指南、RFC、进度与历史记录
```

## 参与贡献

开始前请阅读[协作约定](AGENTS.md)和相关 RFC。修改应包含与范围相称的验证；语言或内存语义变更应明确兼容差异与安全契约。实现过程、逐轮测试计数和基准结果统一记录在 `docs`。

Git 仅保留源码、必要测试输入、可复用脚本、配置与文档。原始基准产物保存在本机忽略目录 `benchmarks/results/`，构建与测试输出同样不提交；历史批次复核与归档规则见[基准证据与归档](docs/基准证据与归档.md)。

```powershell
# 在完成 Release 构建后运行测试
dotnet test Sharpest.sln -c Release --no-build --no-restore

# 完整验证：依赖还原、构建、测试与原生示例
.\eng\verify.ps1 -Configuration Release
```

## 许可证

Sharpest 使用 [MIT 许可证](LICENSE)。
