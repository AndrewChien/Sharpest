# RFC 0261：连续存储默认顺序二分搜索

状态：原型。补充根设计第5.5／8.3节的低分配集合原语。

## 接口与结果

```csharp
ReadOnlySpan<int> keys = [1, 3, 7];
int hit = keys.BinarySearch(comparable: 3); // 1
int missing = keys.BinarySearch(5);         // ~2，插入点为2
List<int> list = new(8) { 1, 3, 7 };
int index = list.BinarySearch(item: 7);     // 2
```

支持 `Span<T>.BinarySearch(comparable)`、`ReadOnlySpan<T>.BinarySearch(comparable)` 和 `List<T>.BinarySearch(item)`，元素为现有整数、char、bool、float／double，以及按 [RFC 0277](0277-enum-default-order.md) 开放的枚举；枚举使用底层整数数值顺序，直接 Span 枚举查询是相对 C# 12 接口约束的显式扩展。标量实参使用现有目标类型转换；默认比较器不构造对象或装箱。Span 的参数名沿 C# API 使用 comparable，List 使用 item。

输入必须按该元素的默认比较顺序升序排列；查询不扫描或修复顺序，对未排序输入不保证搜索结果。命中返回视图内相对下标；重复值允许返回任意相等项，不保证第一项。未命中返回插入点的按位取反 `~insertionIndex`，空输入为 `~0` 即 -1；调用者以 `result < 0` 判断未命中，再用 `~result` 恢复插入点。

整数按其有符号／无符号数值排序，char 按完整无符号 UTF-16 码元排序，false 小于 true。浮点按默认 CompareTo 顺序：NaN 小于所有非 NaN，任意 NaN 彼此相等，负无穷小于有限值小于正无穷，正负零相等。普通浮点运算符语义不变。

List 仅查询 Count 前缀，备用容量、删除尾部及 Clear 后的旧值不参与比较；结果不改变 Count／Capacity。Span 切片返回相对当前切片的下标或插入点。

本 RFC 描述标量默认顺序；[RFC 0266](0266-comparable-sequences.md) 另开放名义实现 IComparable<T> 的非借用 Copy 用户结构体单参数查询，包括接收者快照及可变 CompareTo 的迁移边界。List 范围重载和 null／无类型 default 选择默认比较器见 [RFC 0271](0271-list-binary-search-ranges.md)。Array.BinarySearch 的完整／范围静态入口见 [RFC 0276](0276-array-binary-search.md)；可空元素本身的默认顺序、拥有元素、静态 MemoryExtensions 调用及本 RFC 实例形式的显式方法泛型实参仍未开放。自定义 IComparer 与 Copy 聚合查询由 [RFC 0264](0264-comparer-binary-search.md) 的双参数形式另行支持。用户类型同名实例方法和无关接收者上的源码扩展方法沿普通绑定。错误参数形状和不支持元素报告 SHP3015（List）或 SHP3045（Span），实参类型转换错误沿用 SHP1004 等现有诊断。

## 求值、借用与资源

先求接收者并保留其只读来源，再求一个实参，各执行一次；即使输入为空也求实参。来源从实参求值开始一直保护到查询结束，实参中修改、移动或替换来源仍拒绝，包括嵌套拥有字段。查询结果不保存来源，查询后可恢复原有权限；in List 接收者可以调用。

新增 HirBinarySearch／LirBinarySearch，后者分别保留 Source Place 与 Value Operand，参与确定赋值、只读所有权访问和候选字段路径收集；BorrowReturns 遍历接收者及实参。范围分析保留完整 int 范围：结果可小于 -1，最大插入点 int.MaxValue 的补码为 int.MinValue，不能复用线性搜索的 [-1,int.MaxValue]。

解释器和原生均进行二分查找，查询比较次数为 O(log n)，辅助存储 O(1)，不新增堆分配。不以线性扫描、临时排序、复制、比较器对象或缓存实现查询。接收者或实参自身显式构造容器仍按既有规则计入资源与释放。

## LLVM 实现

按模块实际使用的元素比较身份发射内部 helper，相同存储位宽的有符号／无符号类型分开生成。bool 使用 i8 存储及规范化值，整数使用对应 signed／unsigned 比较，浮点显式组合有序比较与两侧 NaN 分类，不把普通 fcmp 的无序情况误当相等。

low／high 使用64位游标，初始 high 为 length-1；先判断 low<=high，再按 low+((high-low)>>1) 读取中点。空输入不解引用数据指针，非空标量读取 align 1，不假定向量对齐、不越过视图、不写存储、不添加 noalias。结束时将 low 截为 int 后按位取反，避免以有符号 int 计算 length+1。helper 标记只读参数内存访问，不引入 CRT、比较器分配或 CPU 初始化。

该实现给出当前算法及资源契约；本轮短正确性验证不构成 Rust 性能、内存、编译速度或相对 GC 速度达标结论。

## 验证与示例

共同语法用固定 C#12／Roslyn4.14.0 核对结果，解释器资源计数与 LLVM 检查补充查询分配、释放、helper 按需生成及 signedness。覆盖标量边界、空输入、命中与插入点、重复值、切片、List 有效前缀、NaN／无穷／符号零、单次求值、具名参数及所有权冲突。

原生仅运行一个 Release 组合和短保护页用例，不执行旧矩阵或完整字母表。组合覆盖各存储位宽与默认排序及0..33短长度；保护页检查 byte／char／double 的逻辑两端、空指针及只读输入，并核对存储未变。批次与实际验证范围见[进度](../进度.md)，示例见 [binary-search](../../examples/binary-search/README.md)。
