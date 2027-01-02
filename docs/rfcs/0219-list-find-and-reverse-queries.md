# RFC 0219：List 取值与反向谓词查询

状态：原型。接续[只读谓词查询](0218-list-predicate-queries.md)，补齐按条件取得首个／末个 Copy 值，以及从包含式起点反向查找下标。取得全部匹配值的独立集合接续见 [RFC 0220](0220-list-find-all.md)。

## 接口与返回值

~~~csharp
// 内建 List<T> 的成员签名。
T Find(Predicate<T> match);
T FindLast(Predicate<T> match);
int FindLastIndex(Predicate<T> match);
int FindLastIndex(int startIndex, Predicate<T> match);
int FindLastIndex(int startIndex, int count, Predicate<T> match);
~~~

Find 从下标0向右扫描，返回首个匹配值的副本；FindLast 从 Count-1 向左扫描，返回末个匹配值的副本。两者未命中或集合为空时返回 default(T)，不调用 T 的显式无参构造。支持现有 Copy 且具有合法默认值的元素，包括标量、枚举、适用的 struct／记录、元组、可空值和零大小值。返回值保留原元素快照，回调修改按值形参或调用者修改返回副本均不修改集合。

非空委托是 Copy，但没有合法默认值；List<Predicate<int>> 及含必需委托字段的 Copy struct 不能调用 Find／FindLast，报告 SHP3005，即使谓词看起来必定命中。查询不能凭空产生空函数指针。拥有元素仍报告 SHP3057，不通过克隆或隐式共享扩大范围。

FindLastIndex 返回扫描中第一个匹配项在原 List 中的绝对下标，无匹配为 -1。其 Copy 元素不要求具有默认值，因此可查询非空委托元素。现有 unmanaged 泛型可使用三类查询；未证明 Copy 的开放模板拒绝。

## 反向范围

单参数形式搜索整个有效前缀；两参数形式从包含在内的 startIndex 向下搜索到0；三参数形式搜索 count 项，下标依次为 startIndex、startIndex-1、……、startIndex-count+1。count 为0时不调用谓词，但仍验证起点。

非空 List 要求 0 <= startIndex < Count，即使 count 为0也不能使用 Count 或 -1 作为起点。空 List 只允许 startIndex=-1。通过起点检查后，要求 0 <= count <= startIndex+1；两参数形式默认 count=startIndex+1。单参数形式自动使用 Count-1 和 Count，因此空集合合法且不调用谓词。非法范围沿既有 panic70 致命终止，不模拟可恢复的 CLR 参数异常。

接收者先求值一次；全部实参按源码顺序各求值一次，再检查范围，最后才可能调用谓词。支持 match／startIndex／count 具名实参及既有位置规则。空集合也执行谓词工厂；乱序具名参数保持其源码顺序，不能改变 out 声明的确定赋值关系。

扫描严格按对应方向回调，命中后立即短路；仅访问 Count 内的有效元素，不读取备用容量或清理后的历史末槽。Count、Capacity、缓冲区和原元素保持。

## 权限与实现

沿 RFC 0218，从参数求值前到查询结束共享借用来源。支持 in／ref readonly 与合法共享别名，禁止参数使同一来源失效；活跃独占元素引用或可写视图阻止查询。Predicate 的无捕获、非空、名义身份及回调 panic 契约保持；新增查询不引入捕获、异常恢复或完整 List API。

HirListPredicateQuery 增加三个查询种类，结果类型按值查询为 T、下标查询为 int；既有借用返回遍历与参数顺序复用。独立 HIR 解释器自行按方向扫描，取值返回原 Copy 快照，未命中构造有效默认值。

LirNewView 增加默认关闭的 ReverseRange 标记，只改变范围坐标解释，不逆转元素存储。原生发射先区分空／非空并验证包含式终点，再计算 startIndex+1；此时该加法已知不溢出。数量使用无符号比较验证，拒绝负数及过大范围；最后得到从 startIndex+1-count 开始、长度为 count 的正向存储视图。既有数组／Span 正向切片继续使用默认路径。

反向 lowering 从视图长度-1 向0扫描，零长视图从 -1 开始直接结束。内部地址证明满足 0 <= index < 长度；FindLastIndex 加回视图起点得到原集合下标。取值在回调前保存元素快照，命中后复制到结果槽；默认结果按类型默认表示初始化，不执行用户构造。正常出口结束共享借用，保留用户自身索引检查。

算法最坏 O(n)，另加回调成本；无额外堆分配、重分配、中间集合或委托包装，额外存储为固定数量的句柄、游标和 Copy 值。复用现有 LIR 指令与 LLVM 基础操作，无新增运行库 helper 或集合布局。Rust 仍为性能、内存与生成代码主对照；此实现说明和短测不替代性能验收。

固定 Roslyn4.14.0／C#12 实执行用于共同 C# 结果、默认值、范围与求值顺序差分；独立 HIR 检查资源及 panic 次序，少量 release 原生组合检查取值和失败退出。具体范围、原始失败与修正见[进度](../进度.md)，可运行示例见 [list-find](../../examples/list-find/README.md)。Array 的首末取值及反向下标入口见 [RFC 0282](0282-array-predicate-queries.md)。
