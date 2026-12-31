# RFC 0164：只读位置记录的方法重载

状态：原型。接续 [RFC 0047](0047-readonly-positional-records.md)、[RFC 0050](0050-owning-records.md)、[RFC 0078](0078-generic-records.md) 的记录契约，以及 [RFC 0158](0158-ordinary-method-overloads.md)／[RFC 0159](0159-generic-method-overloads.md) 的方法组选择。

## 声明与调用

```csharp
readonly record struct Point(int X, int Y)
{
    public int Sum(int extra) => X + Y + extra;
    public int Sum(bool enabled) => enabled ? X + Y : 0;
}

Point point = new(3, 4);
int result = point.Sum(0); // 7
```

当前支持范围仍是 readonly record struct，包含既有泛型、位置属性与拥有成员。其静态／实例方法可以重载，也可以混合自身带泛型参数与非泛型声明；实例接收者沿记录规则隐含只读。访问权限、签名去重、具名／可选实参、in/ref/out、逐实参转换、泛型推断及约束、静态方法组和声明保持，沿用普通方法规则。

相同方法名不再被记录的名称检查直接拒绝，重复签名仍报 SHP1003。方法与位置属性、getter、常量或枚举的名称冲突继续拒绝；返回类型、默认值、参数名、接收者形式及 in/ref/out 之间的差异仍不能单独区分方法签名。无适用候选报 SHP1004，无唯一更优者报 SHP3063。

## 与合成成员共存

```csharp
readonly record struct Point(int X, int Y)
{
    public bool Equals(bool other) => false;
    public int GetHashCode(int extra) => extra;
    public void Deconstruct(out int a, out int b, out int c)
    {
        a = X; b = Y; c = 0;
    }
}

Point point = new(3, 4);
var (x, y) = point;       // 合成的两个输出
var (a, b, c) = point;    // 用户的三个输出
bool same = point.Equals(new Point(3, 4));
```

满足原合成条件时，Equals、GetHashCode、Deconstruct 的合成入口与用户声明共同进入同名方法组。每个声明有独立内部名称，SourceName 保留源码名称；不以用户声明覆盖合成函数，也不把第一个声明作为固定调用目标。接口实现匹配也在完整组内按签名查找，因此额外重载不会隐藏合成实现。

不同签名的用户 Equals／GetHashCode 不改变原结构相等运算符或无参哈希的含义。ToString 的精确 public override string ToString() 继续沿 RFC 0050；它可以与 ToString(int) 或泛型等普通重载共存。仍不自动生成 ToString／PrintMembers，也不引入 object、装箱或隐式记录格式化。

完整位置 Deconstruct 的显式替换由 [RFC 0165](0165-explicit-record-deconstruct.md) 接续，合法原始声明抑制合成，错误声明直接拒绝。非泛型的本类型 Equals、无参 GetHashCode 和不符合既有 override 形式的无参 ToString 继续报 SHP1003。拥有或未证明 Copy 的记录，以本类型为唯一参数的非泛型 Equals 也保留给既有只读比较协议，不能以 ref/out 变体绕过。规则针对原始声明检查，不因泛型类型替换后签名重合而误报源声明重复。

同输出数量、不同输出类型的 Deconstruct 可以共存；显式 out 类型可以选择，隐式解构仍按 [RFC 0162](0162-deconstruct-overloads.md) 的输出数量和既有并列规则处理，不能从左侧类型或位置子模式反推目标。无法唯一选择时保持歧义。

## 泛型与声明保持

泛型记录复用原方法组、候选推断和具体化缓存。开放方法体固定选中的声明，替换后不重新选择另一个重载；静态方法组同样保持。仅选中方法请求其泛型实例，不生成运行时字典。

合成入口也链接到开放记录的同一成员，保留原始形参类型以参与具体程度比较。例如 R<T>(T Value, int Tag) where T : unmanaged 可声明 Deconstruct(out int a,out int b)：开放签名与合成 out T／out int 不同，在 R<int> 上重合时使用原始声明具体程度，选择用户的显式 int／int 形状。合成入口的内部名称按所属方法组确定，不依赖另一个名称组是否生成了相等或哈希。

原开放模板安全边界保持：unmanaged 只证明 Copy，不证明不透明 T 的相等／哈希能力。未使用模板同样检查，不能借某个具体 int 实参放宽所有权、确定赋值或返回来源要求。

## 所有权与表示

所有权分析发生在唯一目标选定之后。记录接收者只读，其拥有属性和可达负载不能通过重载隐式移走或修改。按值拥有实参只移动一次；借用视图和引用返回沿选中方法的来源契约，out 沿既有初始化规则。

拥有记录仍不合成复制其拥有属性的 Deconstruct；可以自行声明返回 Copy 查询结果等满足既有只读规则的方法并重载。普通一元／二元运算符由 [RFC 0172](0172-user-defined-operators.md) 接续，记录相等运算符仍保留合成入口；拥有记录的 with、可写记录、record class、记录显式字段／构造，以及自定义相等／哈希对合成入口的精确替换仍需独立契约。

复用既有 HirCall／LirCall、借用和清理路径，不增加记录包装、运行时重载表、动态分派或新的 IR 操作。内部名称不是稳定 ABI；导出重载组仍需源码名称唯一的静态包装函数。

## 验证

RecordOverloadTests 覆盖实际 C# 共同结果、HIR 分配／释放、LLVM 生成、少量 Dev／Release 原生执行、签名和生命周期拒绝，以及合成／用户入口各自被直接调用的 LIR 检查。范围包括泛型拥有者与方法、模板声明保持、方法组、接口、Copy 与拥有记录、引用／视图返回、Deconstruct 形状及显式 ToString。

可运行代码见[记录方法重载示例](../../examples/record-overloads/README.md)，具体短批次和验证范围记在[进度](../进度.md)。共同语义与静态资源计数不替代以 Rust 为主对照的运行性能、内存和编译速度验收。
