# RFC 0262：标量默认顺序原地排序

状态：原型。补充根设计第5.5／8.3节集合原语，与 RFC 0261 的二分搜索使用相同默认顺序。

## 接口与顺序

```csharp
Span<int> keys = stackalloc int[] { 7, 1, 3 };
keys.Sort();
int found = keys.BinarySearch(3); // 1
List<byte> list = new(8) { 255, 0, 128 };
list.Sort();
```

支持无参数 `Span<T>.Sort()` 和 `List<T>.Sort()`，返回 void，元素为已有整数、char、bool、float／double，以及按 [RFC 0277](0277-enum-default-order.md) 开放底层整数数值顺序的枚举。排序修改原存储，不消费容器或创建结果数组；空及单元素有效，接收者仍只求值一次。List 只排序 Count 前缀，Count／Capacity 不变，备用容量和清除／删除后的旧值不参与排序；Span 切片只修改自身范围。

整数按其有符号／无符号数值升序，char 按无符号 UTF-16 码元升序，false 小于 true。浮点按默认 CompareTo 顺序，NaN 小于所有非 NaN、NaN 彼此相等、正负零相等；保留每个元素的原始位模式和出现次数，包括 NaN 的符号／载荷与零符号。排序不稳定，不保证相等元素的相对次序；普通浮点运算符语义不变。

本 RFC 描述标量默认顺序；[RFC 0266](0266-comparable-sequences.md) 另开放名义实现 IComparable<T> 的非借用 Copy 用户结构体默认排序，含接收者快照与迁移差异。[RFC 0263](0263-comparison-sort.md) 另开放 Comparison<T> 与非借用 Copy 元素的 Sort(comparison)。结构体 IComparer 排序另见 [RFC 0265](0265-comparer-sort.md)。List.Sort 的范围与默认字面量选择另见 [RFC 0272](0272-list-sort-ranges.md)；Array.Sort 的单数组入口另见 [RFC 0275](0275-array-sort.md)；接口对象／装箱、拥有元素、静态 MemoryExtensions 调用及本 RFC 实例形式的显式方法泛型实参仍未开放。`where T : unmanaged` 模板可保留排序操作，具体化时仍检查实际元素是否具备已支持默认顺序，不因 unmanaged 自动允许一般结构体排序。用户类型同名实例方法及无关接收者的源码扩展方法沿普通绑定。

不支持元素或参数形状报告 SHP3045（Span）／SHP3015（List）；只读 Span 来源报告 OWN2006，只读 List 位置报告 SHP3006。仍执行既有未初始化、移动后使用及借用冲突检查。

## 独占访问与表示

新增 HirSort／LirSpanSort。Span 沿已有可写视图位置执行原地操作；List 先取得独占来源 loan，再建立只覆盖 Count 的内部可写视图，排序后结束 loan，不让内部视图逃逸。LirSpanSort 的真实目标 Place 进入确定赋值、所有权写访问及候选字段路径收集；BorrowReturns 遍历接收者，范围分析使目标候选失效。

排序不允许与仍活跃的共享／独占元素借用或来源视图冲突，嵌套拥有字段同样受保护；先前借用最后使用后可恢复修改权限。查询结果、后续移动或清空不延长排序 loan。本 RFC 无参数形式不执行用户比较代码；Comparison 回调的来源保护与效果另见 RFC 0263。

## 算法与原生生成

解释器与原生使用原地 introsort：不超过16项采用插入排序；较大区间按首／中／末元素的默认顺序选择中位 pivot，进行有界双端分区。每次只递归较小分区，较大分区留在循环中处理；初始深度为 2*floor(log2(n))，分区深度耗尽则对当前区间堆排序。最坏比较次数 O(n log n)，辅助栈 O(log n)，不新增堆分配；不承诺稳定性或当前已达到 Rust 排序性能。

LLVM 仅为模块实际使用的存储及比较身份发射内部 helper，signed／unsigned 同位宽分开，bool 使用 i8 存储。小比较 helper 内联，浮点显式处理 NaN 默认顺序；移动和交换直接读写完整标量，不以浮点算术改写元素。所有索引采用64位，读写前先判断有效区间，align 1，不假设向量对齐、不添加 noalias。空输入不解引用数据指针，单元素不必读写。无需比较器对象、临时数组、CRT 排序或 CPU 初始化。

深度受限的快速分区是当前有界复杂度实现。长单调输入、重复值及特定分布的专门化、代码尺寸与 Rust 主对照的性能调优仍需后续实测，不能仅凭使用某种算法形成整体达标结论。

## 验证与示例

共同语法用固定 C#12／Roslyn4.14.0 核对排序结果，配合解释器资源计数与 LLVM 检查。覆盖全部现有标量、切片哨兵、List 有效前缀、接收者副作用、临时来源、泛型具体化及借用冲突。浮点测试检查 NaN／正负零排序和原始位模式多重集合，不要求相等元素的稳定次序。

只运行短原生优化组合与保护页检查；短长度矩阵包含插入阈值前后、单调／反向／重复／山形／模排列。测试专用导出以零深度直接调用现有 intro helper，确定执行堆排序回退，生产 API 不增加开关。保护页核对 byte／char／long／double 的两端、空指针、排序顺序与完整元素多重集合。测试批次及失败见[进度](../进度.md)，示例见 [scalar-sort](../../examples/scalar-sort/README.md)。
