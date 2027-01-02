# RFC 0290：List 容量属性的精确设置

状态：原型。补充根设计第8.3节的集合存储控制，与 [EnsureCapacity](0093-list-capacity.md)、[TrimExcess](0288-list-trim-excess.md) 和 [Clear](0094-list-clear.md) 配合使用。

## 属性语义

~~~csharp
List<int> values = new(16) { 1, 7 };
values.Capacity = values.Count;
// Count 与 Capacity 均为2，有效元素保持。
int previous = values.Capacity++;
// previous 为2，Capacity 为3，Count 仍为2。
values.Clear();
values.Capacity = 0;
// 释放备用缓冲区，后续仍可 Add。
~~~

开放既有int属性List<T>.Capacity的setter，将容量精确设置为指定值。要求新容量不小于Count，包括Count为0时仍拒绝负数；失败沿既有致命panic70，不提供异常展开或恢复。有效前缀、Count、值的顺序及拥有关系保持，不能通过缩容丢弃有效元素。

设置为相同容量时不调整存储或调用分配器；新容量为0时Count必须为0，释放已有备用缓冲区并安装空数据／零容量。原容量为0而新容量大于0时精确首次分配；原容量与新容量均大于0且不等时请求重分配。容量1的空集合也可直接设为0，不使用TrimExcess的九成阈值。EnsureCapacity及Add的既有增长策略保持。

支持全部既有合法List元素，包括拥有class／struct／string／数组、Copy值、非空委托及零大小值。不要求Copy、默认值、unmanaged或泛型约束。新增加的备用槽位不初始化，不调用用户构造、克隆、Dispose或元素drop；收缩不扫描或清理备用尾部。正常清理仍只处理Count有效前缀及当前缓冲区一次。

## 赋值形状、求值与权限

复用现有属性处理，支持简单赋值及其int表达式结果、整数复合赋值、前后置增减和既有解构赋值目标。接收者只求值一次；复合更新先读取旧容量快照，再执行右侧表达式，最后检查并写入新容量。整数运算的checked／unchecked、转换和求值规则沿用既有int属性，不把溢出后的负数当成有效容量。读取Capacity保持原getter语义，不开放对该值属性的ref／out引用，也不将其当成可变字段。对象初始化器中的Capacity简单赋值另见 [RFC 0291](0291-list-construction.md)。

接收者须可写；支持局部、ref输入、字段、ref返回及完整表达式内的临时拥有List。in／ref readonly、移动或未初始化来源拒绝。即使本次设置相同容量，活跃冲突元素引用／视图也不能绕过权限检查。setter通过既有两阶段接收者借用保护右侧求值，允许临时共享读取Count／Capacity；右侧不得清空、扩容、覆盖或消费同一来源。借用最后使用结束后恢复权限。用户类型同名Capacity属性继续普通解析。

赋值完成后可继续读取、添加、清空、移动、IntoArray及正常释放集合。缩容和增长可能搬迁底层存储，不能保留旧元素地址；结果始终安装重分配器实际返回的数据指针。

## 实现与成本

前端按List元素类型缓存编译器私有getter／setter签名，复用HirPropertyWrite、HirPropertyUpdate及解构目标捕获，不重复实现求值和借用流程。开放泛型体按签名检查输入和权限；具体化重新绑定到具体List类型并请求实际访问器函数体，开放访问器不进入最终LLVM。无约束的ref List<T>包装器可用，不要求元素操作。

具体setter体使用新增HirListSetCapacity／LirListSetCapacity，接入借用返回遍历、确定赋值、来源所有权、drop状态、范围事实失效、独立HIR解释器和LLVM。LLVM只为实际使用的List类型生成容量调整helper，List仍为16字节句柄，无额外权限表或元素有效位图。

正步长分配复用sharpest_alloc_uninit／sharpest_realloc／sharpest_drop；不向重分配器传空指针或零字节，OOM沿既有panic70。零大小元素只调整逻辑容量和数据哨兵，无本机分配或逐项扫描，int.MaxValue边界也不需物化元素。分配器可能原地调整或搬迁并复制字节，其内部临时峰值、RSS及吞吐仍须实测；不承诺重分配内部零复制。

## 验证边界

定向检查核对固定工具链C#共同语义、精确容量、赋值结果、所有整数更新、接收者单次求值与右侧顺序、拥有前缀、非默认值元素、零大小、字段／ref返回／临时来源、无约束泛型及安全拒绝。少量Dev／Release原生检查覆盖有效组合和非法容量；测试IR强制重分配搬迁或返回null，分别验证新地址安装和失败终止，产品分配器保持。

可运行代码见 [list-capacity-setter](../../examples/list-capacity-setter/README.md)，实际短验证、失败夹具与范围见[进度](../进度.md)。Rust仍为性能、内存及生成代码质量主对照；精确容量和短功能验证不替代总体性能、RSS、编译速度或相对GC速度验收。本功能验证不安排长性能校准、全仓回归或历史回放。
