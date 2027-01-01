# RFC 0276：System.Array.BinarySearch 默认顺序查询

状态：原型。补充根设计第5.5节的数组 API，复用已有二分搜索与比较契约。

## 接口与结果

```csharp
using System;

int[] values = { 99, 1, 3, 7, -99 };
int found = Array.BinarySearch(values, 1, 3, 3); // 2
int missing = Array.BinarySearch(value: 5, array: values, index: 1, length: 3); // ~3
```

开放 `BinarySearch<T>(T[] array, T value)` 和 `BinarySearch<T>(T[] array, int index, int length, T value)`，返回 int。支持推断／显式类型参数、具名重排、普通／全局导入、类型／命名空间别名、静态导入和源码遮蔽。范围参数名为 index／length，针值为 value；List 范围的对应名称仍为 index／count／item。

输入的指定窗口须按默认顺序升序排列，窗口外元素不参与查询，可以无序；操作不扫描、修复或排序输入。命中返回完整数组中的绝对下标，重复值不保证返回首项。未命中返回绝对插入点的按位取反，以 result < 0 判断未命中，再以 ~result 恢复插入点。合法零长窗口返回 ~index，包含 index=Length 的末端窗口；空数组返回 ~0。

范围要求 `0 <= index <= array.Length`、`0 <= length <= array.Length - index`，用剩余长度避免加法溢出。空／零大小数组仍校验范围，越界沿既有致命 panic，原生退出70；未使用返回值不能消除必要检查。

## 元素与比较

元素当前须为非借用 Copy，默认顺序支持已有整数、char、bool、float／double、[按底层整数比较的枚举](0277-enum-default-order.md)，或名义实现 System.IComparable<T> 的用户结构体。不因查询只读而隐式复制拥有 class／struct／string／数组；缺失默认顺序沿SHP3045，非Copy／借用元素沿SHP3057。

标量顺序与 Array.Sort 一致：整数按有符号／无符号数值，char 按UTF-16码元，false 小于 true；浮点NaN小于非NaN，NaN彼此相等，正负零相等。查询不修改元素或其浮点位模式。

用户结构体采用“中点元素新快照.CompareTo(针值新快照)”，与 List 查询方向一致。每次重新建立中点快照，可变接收者不跨中点累积状态，不回写来源或调用者针值；只看结果负／零／正，接受int.MinValue／int.MaxValue，不对比较结果取负。Span／ReadOnlySpan 的普通实例查询仍沿RFC0266的针值接收者契约。比较次数和轨迹不属于跨实现保证；CompareTo自身的调用、分配和panic效果保留。

泛型函数需要证明Copy及默认顺序：标量可用 where T : unmanaged，具体化后仍检查实际元素；用户结构体可用 where T : unmanaged, IComparable<T>。无约束T不因调用门面而获得Copy或默认顺序证明。

## 求值、只读借用与寿命

全部实参按源码顺序各求一次，保留值快照；array:可位于value:或范围参数前、中、后。在数组实参位置取得共享借用，后续表达式可以共享读取，但不得修改、移动、替换或释放来源；位于array:之前的表达式仍按普通规则先执行。全部实参求值完成后才验证范围和查询，实参自身失败先于范围失败，空窗口也求针值。

数组不被消费，不改变长度或任何元素，不建立结果数组。in／ref readonly来源及与来源并存的只读视图允许查询；活跃可写元素引用／Span或仍受独占父借用保护的来源拒绝，即使窗口为空。字段、锯齿数组行、ref返回位置和临时数组沿既有寿命规则处理。结果int不保留来源借用，查询后可以恢复写权限、移动或正常释放数组。

Array.BinarySearch方法组转换暂不开放，沿SHP3058明确拒绝，因为普通按值数组委托会消费来源，不能表达本接口的临时共享借用。可由调用者显式提供in数组包装方法。Array.Empty的普通工厂方法组保持支持。

## 编译与资源

门面仍在内嵌Runtime/Array.sp，正常名称／重载／泛型解析后，仅实际内嵌AST声明身份取得数组算法契约。共用参数绑定区分只读查询与可写算法；同名源码或伪造源码路径不能取得可信模板待遇。源码函数体保持有效查询和范围绝对结果换算；仅可信BinarySearch函数中的内部Span查询使用中点接收者，与直接Array调用一致。开放门面模板可暂存未知T的操作，实际调用和具体化仍检查证明，用户模板不放宽。

复用HirBinarySearch，数组次序以-1表示来源，0／1／2表示index／length／value。LIR在array实参出现时建立共享loan，参数结束后通过LirNewView得到内部只读窗口，复用LirBinarySearch和已有LLVM helper；查询结束后显式结束loan。命中相对结果加index，未命中的取反结果减index，沿已有List范围换算得到绝对结果。BorrowReturns遍历记录次序，解释器增加数组存储入口并共用既有二分循环。

不引入新的搜索IR种类、LLVM算法、对象布局或运行库。查询进行O(log(length+1))次比较，查询自身不新增堆分配；标量辅助存储O(1)，用户完整元素快照按sizeof(T)计入，来源构造／显式参数／CompareTo自身的分配另计。不得把这些资源与复杂度契约当作Rust总体性能目标已经达成。

当前不开放Array的IComparer参数、null／default比较器选择、Comparison查询、非泛型System.Array基类重载、可空元素本身的默认顺序、协变、接口对象／装箱、可恢复异常或完整BCL元数据加载。其余已支持Span／List接口保持原契约。

## 验证范围

仅运行直接相关短检查：各标量、NaN／符号零、窗口外哨兵、绝对命中与插入点、零窗口与越界、泛型证明、具名顺序／快照、导入与源码身份、只读来源／活跃独占来源、临时资源、方法组拒绝和可变中点快照。原生限一个有效短组合和一个未使用结果的零大小元素越界用例，不扩展旧原生矩阵或长性能校准。

示例见 [array-binary-search](../../examples/array-binary-search/README.md)，实际批次写入 [进度](../进度.md)。Rust仍是性能、内存和生成代码质量主对照；.NET仅核对共同语义，本功能不构成整体Rust或GC对照验收。
