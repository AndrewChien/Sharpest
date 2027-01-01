# RFC 0171：静态抽象接口只读属性

状态：原型。接续 [RFC 0170](0170-static-abstract-interface-methods.md) 的类型参数静态约束分派，将 [RFC 0072](0072-interface-getters-field-mapping.md)／[0166](0166-reference-getters-indexers.md) 的 getter 表示用于 static abstract get 属性。

## 声明与实现

普通／泛型接口可声明无体的静态抽象 get 属性，例如：

```csharp
interface IDefault<T>
{
    static abstract T Default { get; }
}

class Item : IDefault<Item>
{
    public int Value;
    public static Item Default => new() { Value = 7 };
}

static T Create<T>() where T : IDefault<T> => T.Default;
```

static 必须显式同时声明 abstract；缺少 abstract 报 SHP3040。本 RFC 的 get 访问器没有函数体、表达式体、属性或可见性修饰符。静态抽象 set／get-set 由 [RFC 0235](0235-static-abstract-interface-setters.md) 接续；静态 init、默认实现、静态索引器、static virtual、可变静态字段／自动属性存储及显式接口实现保持未开放。

实现必须是 public static 计算 getter，允许属性表达式体、get 表达式体或 get 块体。返回类型／模式与所选接口契约精确匹配；实例 getter、实例自动属性、普通字段、常量、方法、私有 getter及不同返回类型不能充当实现，报 SHP3041。泛型拥有者按实际类型参数匹配。本 RFC 的只读指接口契约不要求 setter；ref／ref readonly 结果的可写性继续由返回模式决定。

静态属性没有 this，也不接受 ReadOnlyReceiver。接口声明只参与检查，不能进入程序入口、函数体或值布局图。声明及全部实现继续接受未使用模板检查。

## 查找与具体化

经受约束的类型参数读取，例如 C.Value。属性名不接受方法类型实参。接口继承、菱形去重、派生隐藏及无关接口同名歧义沿 RFC 0161／0170；属性与方法也参与同名冲突检查，不按约束顺序选择。

开放读取保存选中的接口 getter 及词法类型环境，具体化按原契约匹配具体实现，包括拥有类型已具体化而成员方法仍泛型的情况。直接和约束读取复用同一实现。读取先于同名普通类型常量／属性解析；没有匹配静态接口约束报 SHP3038，不能借同名类型绕过模板检查。直接通过接口名称读取或调用其委托属性报 SHP3040。

getter 沿普通 HirCall／LirCall 直接调用，不生成接口对象、装箱、动态方法表、泛型字典、属性缓存或单例存储。每次读取都具有独立求值语义；如果实现每次构造拥有对象，每次结果分别转交和释放。优化仍须保持可观察行为与资源契约。

## 委托属性

属性可返回既有 Func／Action 或用户普通／泛型委托。以下形式按属性值而非方法组处理：

```csharp
interface ITransform
{
    static abstract System.Func<int, int> Transform { get; }
}

static System.Func<int, int> Get<C>() where C : ITransform => C.Transform;
static int Apply<C>(int value) where C : ITransform => C.Transform(value);
static int Invoke<C>(int value) where C : ITransform => C.Transform.Invoke(value);
```

读取 getter 得到非空 Copy 函数指针，随后沿目标委托签名调用。名称、可选值、in/ref/out 及返回方式来自委托声明。getter 各次求值一次，不构造包装对象；非委托的按值属性不能被当作函数调用，报 SHP1004。普通静态方法组及其泛型推断继续沿 RFC 0170。

借用返回委托的来源契约声明在 delegate 的 return 目标上，沿 [RFC 0149](0149-delegate-borrowed-results.md) 检查。属性返回函数指针本身不构成借用，不应在属性上声明委托调用结果的来源。泛型委托的拥有输入、视图／引用结果仍保留其真实来源及权限。

## 拥有值与静态借用

按值拥有结果沿普通函数返回规则转交，不隐含克隆、共享寿命或全局根。无约束类型参数仍不能重复消费；静态接口约束不赋予 Copy 或合法 default 能力。

属性本身若返回引用、视图或受支持的借用聚合，必须在属性上无目标地标注 BorrowedFrom。由于没有接收者或显式输入，来源集合只能为空，承诺独立静态存储，例如 `[BorrowedFrom] static abstract ReadOnlySpan<int> Empty { get; }`。未声明契约报 SHP3040，引用 this 等不存在输入报 SHP3043；实现仍须证明返回独立来源，局部数组、栈缓冲区或局部变量不能逃逸。当前已有 Empty 视图可满足此契约；本功能不引入可变全局存储。

## 验证与边界

StaticInterfacePropertyTests 使用固定 Roslyn C# 12 共享值、独立 HIR 分配／释放计数和 LLVM 生成，覆盖标量／拥有工厂、泛型接口及拥有者、继承／隐藏、类型名遮蔽、各类委托属性调用、委托引用／视图结果、静态空视图及借用聚合、重复读取和非法声明。结构检查确认具体 getter 去重、没有分析签名／接口进入执行图。少量 Dev／Release 原生运行核对拥有工厂、直接委托调用及空视图。

可运行代码见[静态抽象接口属性示例](../../examples/static-interface-properties/README.md)，实际批次及失败修正见[进度](../进度.md)。这些检查验证相应功能与资源语义，不代替 Rust 主对照的运行性能、峰值内存、编译速度及完整语言验收。
