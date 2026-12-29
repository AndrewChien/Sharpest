# RFC 0101：集合有序区间删除

状态：原型。扩展 RFC 0017、0020、0094、0095，保持集合布局、有效前缀和确定性清理协议。

## 语法与执行

内建 `List<T>` 提供 `void RemoveRange(int index,int count)`。支持位置实参、`index:`／`count:` 以及全部具名时的乱序；接收者先求值一次，两个实参按源码顺序各求值一次，然后检查范围。byte／char 可提升为 int；裸 default 以 int 为目标绑定。用户类型同名方法仍走正常用户方法绑定。方法类型实参、缺失／重复／未知形参和 ref/in/out 不属于此接口。

```csharp
List<Leaf> values=new(8);
for(int i=0;i<8;i++)values.Add(new(){Value=i+1});
values.RemoveRange(count:5,index:1); // 剩下 1,7,8
values.RemoveRange(values.Count,0); // 有效空范围
```

原 Count 记为 length。必须先验证 `0 <= index <= length`，再验证 `0 <= count <= length-index`；不能用可能回绕的 `index+count <= length` 代替。原生以无符号比较和减法实现，不在失败路径读取、释放或搬移元素。非法范围 panic70，沿用不展开栈的约定。`index==Count,count==0` 合法，负下标或超过 Count 的下标在 count 为0时也非法。

合法 count 为0时保持全部状态；否则按下标递增立即清理 `[index,index+count)` 的拥有元素，把幸存后缀重叠安全地一次搬到 index，然后把 Count 减去 count。存活元素次序保持，方法返回 void；Capacity、缓冲区地址与集合拥有者保持，不分配、重分配或缩容。

Copy 元素只搬移后缀，不逐项清理。拥有元素沿用 class、递归 struct、string 和 Option／Result 活动负载的 drop。移动不克隆、不再次释放幸存值；末尾被腾出的 count 槽属于不可读备用空间，不清零，集合退出也不再清理它们。删除末尾不搬移；零大小 Copy 元素只检查范围并更新逻辑长度。复杂度为 O(被删拥有元素的清理成本＋幸存后缀字节数)。

## 静态安全与兼容

接收者必须已初始化、未移动且可写；只读／in 来源报 SHP3006，实参形状错误报 SHP3015，类型错误沿用 SHP1004。当前安全规则对零长度调用也保留独占写权限要求，活跃前缀／后缀元素借用或集合视图均阻止调用，最后使用后恢复。

复用两阶段接收者借用：允许从同一集合读取 Copy 下标／数量，实参求值期间不能消费或修改同一集合。字段、ref 返回、临时拥有集合及开放／具体用户泛型遵守同一规则。ref 参数不消费集合，无需移走再恢复整个拥有者。

表面调用和有序结果对应 C# `List<T>.RemoveRange`；资源生存期沿用 Sharpest 唯一所有权，立即释放被删值，与 C# 托管引用依赖 GC 的行为分开。Rust 主对照使用 `drop(values.drain(index..index+count))`，确保删除迭代器在该操作内结束并释放剩余被删值；不能把实际清理移到计时外。官方接口资料为 Microsoft Learn 的 .NET10 List.RemoveRange 和 Rust std Vec.drain。

目前没有用户可重入析构或可恢复清理异常；未来开放这些能力时，须重新审查部分删除状态，当前协议不宣称该类异常安全。

## 表示与验证

Windows x64 句柄仍为 `{ ptr data,i32 count,i32 capacity }`，16B，不增加运行时字段。仅为实际调用的元素类型生成 helper：检查、可选清理循环、至多一次 memmove、Count 更新。未使用 RemoveRange 的程序不生成此 helper。HIR 独立逐元素搬移，并将旧末尾槽标为未初始化。

验收覆盖同源码 C#／HIR 差分、O0/O2 原生、具名求值次序、极值／溢出范围拒绝、拥有资源顺序、备用区填毒、真实／强制搬迁后的删除与重填。Rust 完整任务同时构造、消费被删值、删除、读取幸存值并最终清理；逐次 RemoveAt 为相同任务的额外 Sharpest 对照。正常机器码、观察构建的 allocator 请求与进程内存／时间分别报告，不因一次搬移就宣称整体性能达标。

见[原生示例](../../examples/list-remove-range/README.md)和[完整任务探针](../../benchmarks/list-remove-range/README.md)。
