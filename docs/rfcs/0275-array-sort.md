# RFC 0275：System.Array.Sort 单数组原地排序

状态：原型。补充根设计第5.5节的数组 API，复用既有 Span／List 的排序语义和原生 helper。

## 接口与顺序

```csharp
using System;

int[] values = { 99, 7, 1, 3, 88 };
Array.Sort(values, index: 1, length: 3);
Array.Sort<int>(values);
Array.Sort(values, comparison: static (x, y) => x < y ? 1 : x > y ? -1 : 0);
```

开放以下返回 void 的泛型重载：

- `Sort<T>(T[] array)`：整个数组按默认顺序排序。
- `Sort<T>(T[] array, int index, int length)`：指定窗口按默认顺序排序。
- `Sort<T>(T[] array, Comparison<T> comparison)`：整个数组采用显式比较函数。

支持类型参数推断、显式 T、具名实参重排、普通／全局导入、类型／命名空间别名、静态导入及源码遮蔽。范围名称为 index／length，与 List.Sort 的 index／count 区分。

默认顺序支持既有整数、char、bool、float／double、[按底层整数比较的枚举](0277-enum-default-order.md)，以及名义实现 System.IComparable<T> 的非借用 Copy 用户结构体。整数按有符号／无符号数值升序，false 小于 true，浮点沿 CompareTo 顺序：NaN 小于非NaN，正负零相等。排序保留完整元素与浮点位模式，不保证相等项的稳定次序。可空值或普通 Copy 结构体若没有当前默认顺序，可在元素合法时提供 Comparison<T>。

Comparison<T> 必须是现有非空、无捕获的函数地址，按值取得两个 Copy 元素快照，以负／零／正数表示顺序。支持 lambda、方法组、已有 Comparison 及返回比较函数的工厂；Func<T,T,int> 不隐式转换。所有排序元素当前均须非借用 Copy，拥有 class／struct／string／数组不能通过比较回调隐式复制。

可变 IComparable<T>.CompareTo 继续采用 [RFC 0266](0266-comparable-sequences.md) 的快照规则：每次比较取得新的左元素快照和按值右元素，修改接收者不回写原数组。该行为与本机 .NET 某些默认排序路径存在明确迁移差异；不能把依赖可变接收者回写的代码当作共同结果测试。比较次数、轨迹和相等项次序不属于兼容契约。

泛型函数须能证明 Copy，并具有相应默认顺序或显式 Comparison。标量模板可用 where T : unmanaged，具体化时仍检查实际元素；默认用户结构体可用 where T : unmanaged, IComparable<T>。无约束 T 不因调用 Array 门面而自动获得 Copy 或默认顺序能力。

## 求值、借用与范围

操作临时可写借用数组，保留调用者所有权、数组长度和范围外元素。调用后仍可读写、整体移动或正常释放。临时数组也可在调用内排序后清理；不返回内部视图。

所有实参按源码出现顺序各求值一次，保留值快照。array: 可出现在范围参数／comparison: 的前、中、后。数组实参求值时开始两阶段可写借用预留，后续表达式可临时共享读取来源，但不能修改、移动或释放；array: 之前的表达式仍按普通规则执行。全部实参完成后才激活独占访问、验证范围并排序。活跃重叠元素引用或视图阻止调用，只读来源拒绝；零长度不豁免权限检查。

范围要求 `0 <= index <= array.Length`、`0 <= length <= array.Length - index`，避免 index + length 溢出。允许末端零长窗口，空／零大小数组仍验证。非法范围沿既有致命 panic，原生退出70；实参自身失败先于范围检查。比较函数工厂在空／单元素数组上也执行，但长度小于2不调用比较函数或 CompareTo。

## 编译、资源与边界

门面继续位于内嵌 Runtime/Array.sp，按普通名称、重载、泛型与具名实参解析，只有实际内嵌声明的 AST 身份取得临时借用契约。Sort／Reverse 的分派也按该声明身份区分，不依赖具体化后的内部名称、源码路径或用户类型全名。源码同名方法不能取得可信门面模板待遇。

共用数组算法参数绑定保留推断输入和集合字面量元素缓存，避免重复声明 out 变量或重复绑定副作用。HirSort 的参数次序用 -1 表示数组来源，0／1／2表示 index／length／comparison；LIR 在来源位置预留借用、实参结束后建立内部可写视图，复用 LirSpanSort。解释器增加数组存储入口，排序算法与 Span／List 共用。

可信门面源码保留有效排序函数体。仅这些声明的开放模板可保留尚未决定元素顺序的 Span.Sort；实际调用处与具体化后仍检查 Copy、默认顺序和比较签名，普通用户泛型不能借同名类型／伪造路径绕过约束。

沿既有 introsort：小区间插入排序、三数取中分区、深度耗尽转堆排序，只递归较小分区。最坏 O(n log n) 比较、O(log n) 辅助栈；排序自身不新建缓冲区、比较器对象或新增堆分配。比较函数／CompareTo 自身的分配、调用和 panic 继续保留，不把用户回调的成本描述为零。未引入新的 LLVM 排序实现、运行库依赖或布局。

Array.Sort 方法组转换当前与 Array.Reverse 一样报告 SHP3058，避免将保留调用者所有权的接口静默变成按值消费数组的委托。Array.Empty 方法组保持支持。需要委托时可显式定义 ref 数组包装方法。

本 RFC 不开放结构体／接口 IComparer 参数、带 Comparison 的范围重载、键值双数组排序、非泛型 System.Array 重载、协变、接口对象／装箱、捕获闭包、可恢复异常或完整 BCL 元数据加载。其余既有 Span／List 比较器接口保持原契约。

## 验证范围

只做直接相关短检查：标量／IComparable／Comparison 结果、范围哨兵、资源计数、浮点位模式、参数快照、泛型证明、导入与源码身份、借用拒绝及方法组限制。可变 CompareTo 按 Sharpest 契约独立检查。原生限一个短组合和一个非法范围，复用既有后端，不扩展旧排序原生矩阵或运行长性能校准。

可执行输入见 [array-sort](../../examples/array-sort/README.md)，实际批次、失败和修正写入 [进度](../进度.md)。Rust仍是性能、内存及生成代码质量主对照；C#仅核对共同语义，本功能不构成 Rust 总体性能／内存或相对 GC 速度验收。
