# RFC 0095：集合原位有序删除

状态：原型。扩展 RFC 0017、0020、0021、0093、0094，不改变集合表示和有效前缀协议。

## 语法与执行

内建 `List<T>` 提供 `void RemoveAt(int index)`，支持 `index:` 具名实参，不接受方法类型实参、ref/in/out 实参或其他参数。byte／char 沿用现有隐式 int 提升。显式 default(int) 可用；依赖实参目标类型的裸 default 仍受既有内建实参绑定限制，本轮未接通。用户类型同名方法仍按原有方法绑定规则处理。

```csharp
List<Leaf> values=new(4);
for(int i=0;i<4;i++)values.Add(new(){Value=i+1});
values.RemoveAt(index:1);          // 1,3,4
values.RemoveAt(values.Count-1);   // 1,3
values.Add(new(){Value=7});        // 1,3,7，仍为原容量
```

接收者先求值一次，随后 index 求值一次，最后执行删除。原 Count 保存于操作入口；先以无符号比较检查 `index < Count`，负数、空集合或越界均在读取／释放元素前触发既有 panic70，不展开栈。不能把 Capacity 范围当成有效元素。

成功时只立即释放被移除元素的拥有资源，沿用 class、递归拥有 struct、静态／动态 string 和变体活动负载的 drop 协议。随后把 `[index+1,Count)` 重叠安全地搬到 `[index,Count-1)`，更新 Count 为原值减1；剩余元素次序保持。元素转移所有权，不克隆、不对搬移后的元素再次 drop。返回 void。

Capacity、缓冲区地址和集合拥有者保持；删除不分配、重分配或缩容。末尾删除无需搬移。旧末槽变为不可读备用空间，无需清零，也不能在集合退出时再次清理。空大小 Copy 元素只检查下标并更新逻辑长度；一般 Copy 元素只搬移字节。复杂度为 O(后缀长度) 加被删元素清理成本。

## 静态约束和兼容

接收者必须已初始化、未移动且可写。in／readonly 来源报 SHP3006，实参形状错误报 SHP3015，类型不匹配沿用 SHP1004。活跃元素引用或集合视图阻止删除，即使引用指向未搬移前缀也保持同一保守规则；最后使用后权限恢复。字段、ref 返回、临时拥有集合和用户泛型模板均遵守同一约束。

接收者采用既有两阶段借用：`a.RemoveAt(a.Count-1)` 或从集合读取 Copy 下标合法；实参求值期间消费或修改同一来源不能绕过保留借用，嵌套于 Add／EnsureCapacity 等外部操作时同样检查。ref 参数修改不消费整个集合，不需要重新赋回拥有者。

C# 外观与有序结果保持；Sharpest 按唯一所有权立即清理被删资源，C# BCL 则依赖 GC。Rust `Vec::remove` 返回拥有元素；主对照需显式 drop 返回值才与本 API 的资源生存期相当。当前没有可重入用户析构或可恢复清理异常，新增这些能力时须重新审查部分删除状态。

## 表示和验证

Windows x64 句柄保持 `{ ptr data, i32 count, i32 capacity }`，16B。LLVM 按实际使用的元素类型生成删除 helper，边界通过后调用现有 drop，再使用重叠安全 memmove；没有删除调用的程序不生成 helper。HIR 解释器独立逐槽搬移并把旧末槽标记未初始化。

验证覆盖同源码 C# 差分、独立 HIR、O0/O2 原生、静态拒绝、panic70、备用区填毒、真实／强制搬迁后的删除和拥有资源事件次序。Rust 主对照包含完整构造、删除、读取与最终释放；资源计数、实际机器码和时间／RSS 分开判断，不以减少操作路径的分配推断全局性能已经达标。

见[原生示例](../../examples/list-remove-at/README.md)和[Rust 完整任务探针](../../benchmarks/list-remove-at/README.md)。
