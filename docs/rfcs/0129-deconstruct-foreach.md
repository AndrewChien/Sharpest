# RFC 0129：foreach 的 Deconstruct 解构

状态：原型。将 [RFC 0128](0128-deconstruct-patterns.md) 的方法解构接入 [RFC 0126](0126-tuple-foreach.md) 的循环头，沿用数组、List、Span／ReadOnlySpan 和显式 IntoIter 来源。

## 语法与查找

```csharp
readonly record struct Point(int X, int Y);
Point[] points = { new(3, 4) };
foreach (var (x, y) in points) sum += x + y;
foreach ((int x, int y) in points) sum += x + y;
foreach (var ((x, y), tag) in nested) sum += x + y + tag;
foreach (var (child, tag) in owned.IntoIter()) Consume(child);
```

每层输入若为内建元组，继续按字段展开；否则调用数量匹配的 Deconstruct。声明式嵌套可以自由组合两种来源，包括一个模式中同时存在原元组拥有字段和方法 out 输出。头部仍只接受新声明或丢弃，显式／混合类型、局部作用域及名称冲突沿用原规则。

方法签名、可访问性、实例／接口约束和扩展查找复用 RFC 0128，隐式重载按 [RFC 0162](0162-deconstruct-overloads.md) 依输出数量及并列规则选择。泛型扩展仅从接收者推断，开放模板选择及接收者捕获效果在具体化时保持。Copy 记录已有的 public 合成方法参与接口实现检查，要求参数、返回和接收者效果匹配；泛型记录同样适用。拥有记录仍不合成 Deconstruct，接口声明不能凭空使其获得该方法。

## 来源与输出的不同权限

普通遍历继续保留来源所有权。Copy 元素复制，可写 struct 的 Deconstruct 在独立值快照上执行，不改写原集合元素。拥有元素按 in 观察：可调用只读 class 方法，包括 ReadOnlyReceiver 声明的方法；需要可写 class 接收者时拒绝。需要移动拥有 struct 或按值消费拥有接收者的方法，同样不能从普通遍历的只读元素取得所有权。

显式 IntoIter 逐项转交来源元素，允许将拥有 struct 移至解构快照或按原接收者规则调用可写 class 方法。class 的可写方法仍须遵守既有字段恢复及借用规则。接口或 struct 约束不证明 Copy；泛型普通遍历中需要消费不透明 T 的方法拒绝，unmanaged 可证明复制，class 约束及只读接口方法可维持借用。

原元组拥有字段的直接投影仍产生 in 绑定，不能消费或修改可达负载。Deconstruct 的 out 输出则是方法交出的值：Copy 输出复制，拥有输出转交给循环变量。即使原元素是借用的 class，方法新建的拥有输出仍归循环变量，可消费、返回或合法修改 class 负载。方法体不能通过只读接收者移出原拥有字段来伪装成独立输出。

全部循环绑定的位置仍只读，不能重新赋值、增减或取可写 ref；拥有输出的 class 负载与位置本身分开判断。一个嵌套头部中的原来源借用与新拥有输出分别保留权限，不能因为外层来源借用而把新输出错误变成借用，也不能因存在新输出就放开原字段的修改／移动。

## 求值、寿命与清理

来源表达式只求一次，空来源不调用 Deconstruct。每项进入独立循环作用域，先执行所需方法及叶转换，然后进入循环体；嵌套从左到右展开。接收者快照、out 局部和输出聚合在头部内部作用域保存，选定的拥有输出只移动一次到用户绑定。

未转交的输出、丢弃资源和消费接收者剩余字段在循环体之前清理。直接借用的原元组丢弃字段继续归容器所有，不因头部结束而释放。用户绑定持有的拥有输出保持到本轮退出或显式转交；continue、break、return 和嵌套循环沿用现有作用域清理，消费迭代器最终只清理剩余后缀。

仅指向原来源的拥有字段别名在头部临时量清理后建立并覆盖循环体，不留下指向已释放输出聚合的别名。原来源冻结、临时来源延长到循环退出、动态元素不能借用返回、扩容／重绑定失效保护均不放宽。

## 实现与边界

前端递归传递每层输入是否来自借用来源。遇到方法解构时复用 HirDeconstruction，将返回聚合保存为头部私有局部，并把其后代标为独立输出；遇到原元组则保留输入来源。Copy／拥有用户局部先声明，内部头部完成初始化和清理，原来源借用随后绑定。执行仍复用 HirForEach、HirBlock、现有赋值与借用节点；没有新增 HIR/LIR 节点、LLVM 指令、目标运行时或遍历堆包装。

同步用户枚举来源按[RFC 0307](0307-pattern-foreach.md)接入本文头部与清理；await／ref 解构 foreach、已有目标头部、完整重载解析及借用 out 输出仍未开放。is 位置查询另见[RFC 0131](0131-positional-is-patterns.md)。this ref／out 扩展不参与方法解构。普通遍历不自动消费拥有来源，需要消费时必须显式 IntoIter；这些所有权差异不能描述成完整 C# 行为兼容。

短验证使用 C# 共享值、独立 HIR 资源计数及丢弃顺序、非法移动／只读／开放模板反例和少量 dev／release 原生结果。C# oracle 的 IEnumerable 适配器只核对值，不证明原生资源行为。Rust 仍是性能、内存和代码质量的主对照，本 RFC 不从功能接通或局部分配计数推导达标。用法见[可运行示例](../../examples/deconstruction-foreach/README.md)，实际批次与失败修正见[进度](../进度.md)。
