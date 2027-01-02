# RFC 0283：System.Array 保序转换

状态：原型。补充根设计第5.5节的数组 API，复用 [Converter 与 List 映射](0221-list-convert-all.md)、[List.IntoArray](0018-consuming-list-to-array.md)及[数组门面借用](0282-array-predicate-queries.md)。

## 接口与类型

~~~csharp
int[] values = { 1, 7 };
Leaf[] mapped = Array.ConvertAll(values, static item => new Leaf { Key = item });
values[0] = 99;
// mapped.Length == 2，mapped[0].Key == 1，mapped[1].Key == 7。
~~~

开放 `System.Array.ConvertAll<TInput,TOutput>(TInput[] array, Converter<TInput,TOutput> converter)`，返回独立拥有的 `TOutput[]`，长度与来源一致。元素按原下标递增处理，每个输入按值复制一次交给 converter，回调恰执行一次，返回值按顺序转入对应结果槽。

支持正常类型推断、两个显式类型实参、具名实参重排、别名、静态导入及源码同名遮蔽。Converter 身份独立于同签名 Func，仍为非空、Copy、无捕获单播委托；可用既有 lambda、匿名方法、静态／泛型方法组和委托变量。输出从回调签名及已有泛型推断规则取得；单独的接收结果变量类型不反推未知输出，无目标的 `new()` 需显式提供完整方法类型实参。

输入须为非借用 Copy。现有数值、bool、枚举、适用结构体／记录、可空值及委托可用，拥有 class／string／数组及含拥有字段结构体不能隐式按值复制，即使输入为空也报告 SHP3057。回调修改 Copy struct 参数不回写来源。

输出不要求 Copy 或合法默认值，可以是当前连续存储允许的标量、枚举、委托、元组、可空值、Copy／拥有 struct、唯一 class、string 及拥有数组。非空委托和没有合法默认值的拥有元素可直接逐项构造，无需先制造默认元素。借用视图、嵌套 List、迭代器及其他非法集合元素仍按原边界拒绝。

用户泛型须证明输入 Copy，当前 unmanaged 输入约束可用；输出泛型可以无约束，在合法类型实参上具体化。真实内嵌 Array.sp 模板仅为第一个类型参数赋予内部 Copy 证明，实际调用检查输入，输出不获得 Copy／默认值证明；不改变用户泛型语义，不授予用户同名声明或伪造运行库路径任何能力。

## 求值、借用与清理

array 与 converter 按源码顺序各求值一次并保存；converter: 可排在 array: 之前。数组实参求值处开始共享借用，覆盖后续实参及全部映射，支持 in／ref readonly 来源。位于来源实参之前的修改正常执行；之后可共享读取，不能修改、替换、移动或释放来源，活跃独占引用或可写视图仍阻止调用。即使数组为空，也执行 converter 工厂，然后返回空结果，不调用回调。

映射结果拥有独立缓冲区及逐项转入的拥有负载，不保留来源借用。正常结束后可以独立修改、覆盖、移动或清理两侧；允许 `values = Array.ConvertAll(values, ...)`，先构造完整新结果再释放旧来源。临时输入在调用结束后正常清理，忽略结果也完整执行回调并清理结果。

构造期间只维护已初始化前缀，当前回调的拥有输出追加后从临时槽转出，下一轮不得重复释放；零次迭代不得清理未初始化输出。完整结果转交为数组后只由数组拥有，内部构建句柄不再清理已转出的缓冲区或负载。

回调按原数组顺序执行，panic、容量检查失败及分配失败沿既有致命终止契约，原生退出70；不提供部分结果、异常展开或恢复。正常路径的拥有清理与致命退出边界保持区分。

## 存储与实现

最终长度在回调前已知，因此结果缓冲区一次精确预留 `Length * sizeof(TOutput)` 的元素负载存储；空结果和零大小元素不请求该缓冲区的堆存储。回调自己的分配与输入表达式成本另计。不按幂次扩容，不复制输入缓冲区或构造每项共享控制块；没有额外拥有元素默认初始化。

门面绑定为内部 HirListConvertAll 加 HirIntoArray。前者保留现有List结果构造类型，新增可选的0（source）／1（converter）源码参数次序；List实例调用维持先接收者后回调的规则。借用返回分析、独立HIR解释器与lowering均按该次序处理来源和回调；输入从List推广到数组／List共有的序列读取。

lowering复用LirNewList按来源长度建立私有结果、经证明的输入下标访问、间接LirCall及LirListAdd消费输出。每个输入恰好对应一个输出，正常完成时Count等于预留Capacity；已有LirIntoArray直接转交完整缓冲区，不做第二次分配、复制或收缩重分配。零大小元素沿现有逻辑长度协议转交。内部List仅是编译器构建状态，不产生另一个结果缓冲区或运行时List对象。

运行库Array.sp保留等价的真实泛型构建循环及IntoArray转交体。不新增LIR指令、LLVM helper、数组布局或运行库依赖。当前Array.ConvertAll方法组转换沿SHP3058拒绝，因为按值数组委托不能表达保留调用者所有权的临时共享借用。

算法O(n)，另加回调成本；结果空间O(n * sizeof(TOutput))，辅助状态为固定数量的句柄、游标和当前输入／输出。Rust仍为性能、内存与生成代码主对照；资源契约及短检查不表示已达到总体性能或相对GC速度目标。

## 验证与示例

短检查覆盖Copy输入、拥有及无默认值输出、精确结果存储、分配／重分配／正常drop、空与零大小、来源独立性、泛型推断、具名求值顺序、共享借用及拒绝边界。原生仅保留一个有效组合和一个零大小未使用结果的回调panic；不运行长性能校准、全仓回归或历史回放。实际范围及失败记录见[进度](../进度.md)，示例见[array-convert-all](../../examples/array-convert-all/README.md)。
