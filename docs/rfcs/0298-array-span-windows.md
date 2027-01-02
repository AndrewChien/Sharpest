# RFC 0298：数组 AsSpan 位置重载与具名切片参数

状态：已实现当前子集。

## 接口与迁移语义

数组的实例形式 AsSpan 返回同一缓冲区的可写借用视图，支持下列入口；参数名称区分大小写。

| 调用形式 | 参数名 | 结果 |
| --- | --- | --- |
| `array.AsSpan()` | 无 | 完整数组 |
| `array.AsSpan(int start)` | `start` | 从 start 到末尾 |
| `array.AsSpan(int start, int length)` | `start`／`length` | 指定起点和长度 |
| `array.AsSpan(Index startIndex)` | `startIndex` | 解析位置后的后缀 |
| `array.AsSpan(Range range)` | `range` | 解析半开范围后的窗口 |

前两个整数入口及完整数组入口保留原行为。`Index`／`Range`可直接使用`^2`、`1..^1`，也可保存、传参或从函数返回。`^0`允许得到末尾空视图，`Range.All`取得完整范围，`default(Range)`取得起点处空范围。解析后必须满足`0 <= start <= end <= Length`；int起点／长度需满足`0 <= start <= Length`和`0 <= length <= Length-start`，用不溢出的检查方式拒绝非法范围，原生进程panic退出70。未使用结果也保留实参效果和检查。

`Span<T>`和`ReadOnlySpan<T>`的`Slice(int start)`及`Slice(int start,int length)`支持相同的`start`／`length`名称和具名重排；只读接收者仍返回只读结果。Slice继续只接收整数，不增加Index／Range重载。

重载解析复用既有参数转换：int及可隐式转int的窄整数选择整数入口，显式Index／Range选择对应入口，合法用户隐式转换也参与选择。`startIndex:1`按Index进行隐式转换并保留其构造检查；`range:new(1,^1)`和`startIndex:default`按形参取得目标类型。无名称的`AsSpan(default)`、`AsSpan(new())`和`AsSpan(new(1))`按共同C#接口报告重载歧义，须用参数名或显式类型消歧。参数名不能跨重载混用，不接受ref／in／out实参。

## 求值、来源与资源

接收者先求值，每个实参随后按源码顺序恰执行一次并保存值快照。例如`array.AsSpan(length:ReadLength(),start:ReadStart())`先执行ReadLength。所有int实参完成后才检查切片范围，因此前面的非法整数范围不跳过后面的实参。Index／Range本身的构造检查保持原时机；构造失败会按普通表达式规则阻止后续求值。函数调用形式可独立成语句，忽略结果不会把越界变成无操作；裸范围下标不因此成为合法语句。

切片建立期间先保护原来源，实参工厂不能覆盖、移动、释放来源或与其借用冲突。结果沿原整段借用规则维持权限，最后使用后恢复；空视图同样保护来源，不新增区间不相交证明。可写结果不能从in／ref readonly数组取得，只读赋值转换也不会跳过可写AsSpan的权限检查。具有合法来源契约的ref数组参数可以返回子视图；局部拥有数组、临时拥有数组或方法栈缓冲区不能通过保存或返回视图逃逸。临时数组可在同一完整表达式内使用，随后清理。

数组`array[range]`继续复制Copy元素为独立拥有数组；`array.AsSpan(range)`只借用原缓冲区，因此可用于既有合法的拥有元素而不克隆它们。视图表示、元素步长、来源分析和清理沿原协议，不新增结果堆分配或原生运行时对象。调用者数组及用户实参工厂自身的分配照常计算。

## 编译路径与边界

绑定器用既有重载选择及具名参数映射校验签名，Index／Range以[RFC 0296](0296-index-range-values.md)的内建表示进入现有HirRange；保存Range只求值一次。HirView只增加长度实参先求值的编译期标记；解释器和LIR依据该标记保持源码顺序，接收者预留、边界检查和视图构造不增加新LIR指令。

单实参AsSpan在存在位置重载候选时按需加载位置源码门面，包含仅出现`startIndex:default`／`range:new()`的情况。只有`start:`的整数调用不因此加载位置门面，完整数组和两个整数入口也无需加载。门面加载与现有其他内建API一样采用保守的语法扫描；用户同名System.Index／System.Range不能取得内建位置字段表示。普通用户成员和无关接收者扩展继续普通解析。

当前只开放数组的实例AsSpan；静态MemoryExtensions、显式方法类型实参／方法组、string.AsSpan和List的Index／Range接口继续建设。不引入CLR空数组引用的null语义，数组拥有及借用限制与现有语言契约保持一致。

## 验证范围

使用共同C#执行作语义差分，定向验证位置值、默认／目标类型参数、具名顺序和值快照、空尾端、原地修改、拥有元素、泛型借用返回、临时表达式清理、重载歧义、类型遮蔽、权限／来源／逃逸和非法范围。少量Dev／Release原生组合确认真实写入、求值顺序与忽略结果仍保留的Release检查；不安排长性能校准、旧原生矩阵或全仓回归。

可运行示例见[array-span-windows](../../examples/array-span-windows/README.md)，实际验证及失败记录见[进度](../进度.md)。Rust仍为运行性能、内存及生成代码质量主对照；共同C#结果和解释器资源计数不替代整体性能、RSS或编译速度验收。
