# RFC 0221：Converter 与 List 保序转换

状态：原型。接续[保序独立过滤](0220-list-find-all.md)，提供 System.Converter<TInput,TOutput> 与 List<TInput>.ConvertAll<TOutput>(converter)，以现有 C# 拼写将 Copy 输入映射到独立拥有的结果集合。

## 接口与类型

~~~csharp
List<int> values = new(8) { 1, 7 };
Converter<int,Leaf> create = static input => new Leaf { Value = input };
List<Leaf> mapped = values.ConvertAll(converter: create);
values.Clear(); // mapped 仍拥有各自的 Leaf。
~~~

Converter 是名义独立、非空、Copy 的单播函数指针，沿用现有无捕获 lambda、匿名方法和静态方法组规则，不分配委托包装对象。其唯一按值形参名为 input，支持 map(input: value) 与 map.Invoke(input: value)。当前 Windows x64 大小／对齐均为8字节；不能默认初始化、赋 null，或与相同签名的 Func<TInput,TOutput> 隐式互转。类型缓存、泛型替换、重载筛选及类型实参推断都须保留 Converter 身份。独立 Converter 可接收拥有输入并转交拥有输出，沿用普通调用的所有权规则；借用返回仍须使用带来源契约的用户委托。

ConvertAll 接受单个按值 converter，支持位置实参或 converter:，可显式提供一个输出类型实参。省略时，从已有 Converter、方法组按已知输入选定的返回类型，或 lambda 在已知输入下的显式／自然结果推断输出；复用共同 lambda 输入绑定，不重复绑定回调体。没有足够结果信息的 new() 等表达式须显式指定输出。已有 Func 不充当 Converter，也不从接收结果的变量声明反推回调类型。

输入须为现有可证明 Copy 的集合元素，开放泛型例如 where TInput : unmanaged。拥有输入或缺少 Copy 证明报告 SHP3057，不通过隐式克隆、消费来源或共享所有权来满足回调。输出不要求 Copy 或合法默认值，支持现有连续存储允许的标量、枚举、委托、元组、可空值、struct、唯一 class、string 及拥有数组；也支持无约束输出泛型在合法实参上的具体化。借用视图、嵌套 List、迭代器和其他非法集合元素仍按既有类型边界拒绝；不因映射接口扩大连续存储的范围。

## 求值、权限与清理

接收者先求值一次，converter 随后求值一次；即使来源为空，也执行 converter 工厂。仅访问调用时 Count 内的有效前缀，不读取备用容量、Clear 后或删除留下的旧末槽。按原下标递增，每个元素复制一份作为按值输入，恰调用一次回调，再把返回值消费到结果尾部，保持顺序。回调修改 struct 形参不改变来源。

从 converter 求值前到完整遍历结束共享借用来源，支持 in／ref readonly 及合法共享别名。参数工厂可临时 in 读取同一来源，不能修改、扩容、清空、移动或释放来源；活跃独占元素引用及可写视图仍阻止调用。形状错误报告 SHP3015，无法推断有效输出报告 SHP3038；确定赋值、转换、移动和借用冲突沿既有诊断。

结果独立拥有缓冲区与逐项转入的拥有负载，不保留来源借用。完成后可分别修改、清空、覆盖、移动或释放来源与结果，也可忽略返回值。正常清理只处理已初始化的有效前缀并释放缓冲区；回调返回的拥有值在追加后不再归临时槽所有，循环下一轮不能重复释放，零次迭代也不得清理未初始化负载。没有新增隐式克隆或每项共享控制块。

回调 panic、容量越界和分配失败沿现有致命终止契约，不提供部分结果、异常展开或恢复；正常返回时的完整清理仍须独立验证。

## 存储与实现

结果 Count 从0开始，容量一次精确预留为原 Count，不按来源 Capacity 复制备用空间。空结果无缓冲区分配；非空零大小元素仍维护逻辑数量和容量，不声称请求本机堆存储。正常映射的结果缓冲区不重分配，回调本身仍可能分配。与 FindAll 的按命中增长不同，映射的最终数量在遍历前已知，无需第二次回调或中间集合。

绑定产生 HirListConvertAll，借用来源遍历包含接收者与 converter。独立 HIR 执行器保留增长中的结果根，跨回调保护已初始化前缀，并复用既有缓冲区分配、AddToList 所有权转交与资源追踪。

Lowering 保存来源、函数地址与原 Count，建立共享借用，以 LirNewList 创建结果，再用内部索引加载 Copy 输入、LirCall 调用函数指针、LirListAdd 消费输出。内部索引满足 0<=index<原Count，私有结果在完成前无源码别名；追加复用既有拥有临时清零与正常清理机制，结束来源借用后转交结果。不新增 LIR 指令、LLVM helper 或集合布局。

遍历 O(n)，另加回调成本，额外状态为固定数量的句柄、游标及当前值，结果存储与回调负载另计。这些算法性质不替代运行性能、整体内存和编译速度验收；Rust 仍为这些目标的主对照。

## 验证与入口

固定 Roslyn4.14.0／C#12 实执行只用于共同 C# 语义差分；独立 HIR 检查结果顺序、来源独立性、求值次数、分配／重分配／drop 与 panic 次序。短测覆盖拥有 class／struct／string／数组结果、无默认值委托元素、泛型替换与推断、零大小与空结果、来源保护及拒绝边界；少量 release 原生组合检查实际映射及结果使用。不展开全量回归、配置矩阵或长性能校准，实际验证范围及失败修正见[进度](../进度.md)。可运行示例见 [list-convert-all](../../examples/list-convert-all/README.md)。数组来源与同长度数组结果入口见 [RFC 0283](0283-array-convert-all.md)。
