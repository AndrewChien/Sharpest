# RFC 0213：跨文件 partial 只读位置记录

状态：原型。接续 [RFC 0212](0212-partial-types.md)，将现有 readonly record struct 及其泛型形式接入同次编译的多个源码部分。

## 声明与位置参数

~~~csharp
// Packet.Data.sp
using Code = short;
public partial record struct Packet<T>(Code Kind, T Value) where T : unmanaged;

// Packet.Methods.sp
public readonly partial record struct Packet<T>
{
    public T Read() => Value;
}
~~~

同一命名空间、名称及泛型参数数量仍标识一个类型。所有重复声明需要 partial，相同记录种类和参数名称／顺序；不能将普通 struct、record class 和 record struct 合并。显式 public／internal 冲突、重复位置参数列表及不等价约束报 SHP3068。

每个完整记录至多一个部分写出位置参数列表，包括空列表。没有列表时沿已有空记录规则；不能在多个部分分别补充位置参数。readonly 可以仅出现在一个部分，合并后的记录整体只读。可写记录和 record class 仍未开放。

所有输入须显式参加同一次编译，partial 不自动查找文件。

## 原始上下文及完整成员

保留全部原始语法节点。存在位置参数时，以该原始声明建立位置属性、默认值和泛型定义，避免输入顺序改变别名、导入或默认值环境；各部分成员继续使用其自身文件及词法上下文。unsafe 不跨部分传播。

常量、普通／泛型方法、getter、受支持的运算符／转换及非泛型记录内的嵌套枚举汇入完整成员集合。位置属性与显式成员冲突、重复签名和记录合成成员替换规则保持；普通方法重载、显式完整位置 Deconstruct、既有 ToString 覆写、nameof 和 using static 可使用其他部分的成员。

接口列表跨部分取并集，合成位置属性可满足现有接口 getter 形状。泛型约束沿 RFC 0212：省略全部约束子句的部分继承完整约束，多部分各自声明时整组类别、new() 和实际接口集合须等价。每部分的参数、属性和成员形态均检查，不能通过拆分声明绕过拒绝规则。

位置默认值沿声明位置解析。当前标量常量转换和 default(Type) 也解析整型／bool 类型别名，使用实际类型身份和既有 checked／unchecked 规则；同名泛型参数优先，不能借别名将泛型转换误判为常量。未支持的非标量常量不会因此获准。

## 布局与所有权

位置属性的次序由唯一位置列表决定，不受其他部分及输入文件顺序影响。合并后的记录、具体泛型实例及合成入口仍去重，复用已有 HIR、LIR、LLVM 和目标布局，不增加每部分对象、对象头、分派或分配。

Copy、默认值、with、比较／哈希和 drop 取决于完整实际字段及既有泛型证明。拥有记录保持移动及只读属性借用，不能从只读属性搬出拥有负载，也不能在拥有者失效后继续使用其借用。开放泛型不能因某个具体实例恰好可比较而绕过模板限制。

## 范围与验证

共同 C# 子集使用固定 Roslyn 4.14.0／C#12、独立语法树及正反输入顺序执行对照。独立 HIR 执行核对拥有负载分配／释放、移动拒绝和零分配值布局；一次限时原生执行覆盖跨文件泛型位置属性、成员、with 和 sizeof。具体命令、计数及中间失败见[进度](../进度.md)。

显式存储字段／构造、替换位置属性、泛型记录中的嵌套枚举、记录类型属性、变型等已有迁移限制保持。例如 C# 接受在另一部分写出同类型的显式位置属性，Sharpest 仍拒绝替换该合成属性，不将其误记为 C# 非法。方法的partial定义／实现分离由[RFC 0319](0319-partial-methods.md)接续；既有不支持的嵌套class／struct仍未开放。

示例见 [partial-records](../../examples/partial-records/README.md)。这项声明组织能力与布局验证不替代 Rust 性能／内存、相对 GC 速度或完整语言验收。
