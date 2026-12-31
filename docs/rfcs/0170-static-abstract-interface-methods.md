# RFC 0170：静态抽象接口方法

状态：原型。在 [RFC 0070](0070-static-interface-constraints.md)／[0161](0161-interface-method-overloads.md) 的静态约束分派和 [RFC 0169](0169-generic-interface-methods.md) 的泛型接口方法上，支持 C# 12 的 static abstract 方法语法。

## 声明与实现

普通和泛型接口可以声明无体的普通／泛型 static abstract 方法，由实现类型的 public static 方法满足。

```csharp
interface IFactory<T>
{
    static abstract T Create(int value = 7);
    static abstract U Echo<U>(U value);
}

class Item : IFactory<Item>
{
    public int Value;
    public static Item Create(int input = 70) => new() { Value = input };
    public static V Echo<V>(V input) => input;
}

static T Make<T>() where T : IFactory<T> => T.Create();
```

实现匹配包含方法名、静态／实例形式、方法泛型元数、全部显式形参类型／模式及返回类型／模式。静态方法的第一个显式参数也必须精确匹配，不能按实例接收者跳过。方法类型参数按位置重命名，类别约束及名义接口约束闭包沿 RFC 0169 比较。参数名和默认值不参与实现身份。

static 必须显式同时声明 abstract；不带 abstract 的静态接口方法报 SHP3040。静态方法没有 this，也不接受 ReadOnlyReceiver。缺少 public 匹配实现或静态／实例形式不符报 SHP3041，未调用实现同样检查。接口方法不是程序入口，static abstract Main 不能成为入口或生成待执行函数体。

## 约束查找与目标保持

通过具有对应接口约束的类型参数调用，例如 C.Create(...) 或 C.Echo(value)。泛型实参可显式提供或沿现有参数规则推断；返回上下文不补足缺失类型参数。直接经接口名调用或取得方法组报 SHP3040。没有匹配静态约束时报 SHP3038，不能回退到与词法类型参数同名的普通类型。

接口继承、菱形去重、派生同名隐藏及无关接口歧义沿 RFC 0161。先完成成员查找，再按调用形式筛选同一接口中的静态／实例候选；C.Read(...) 选择静态组，value.Read(...) 选择实例组。无关接口的同名成员仍报 SHP3042，不因静态／实例形式不同而合并或绕过歧义。

开放模板保存选中的接口声明、方法类型实参及词法类型环境。具体化按该契约找到实现，再使用已确定的方法实参取得具体函数；实现额外增加的更优重载不能改写已检查的选择。泛型拥有者已具体化而方法参数仍开放时，也必须完成约束目标映射。

具名实参和可选默认值来自接口，表达式按源码顺序各求值一次。上例 Make<Item>() 得到 Value 为 7 的对象；直接 Item.Create() 使用实现默认值 70。直接调用和约束调用复用同一实现实例，约束分析签名和接口声明不请求函数体。

## 方法组

静态抽象方法可以在明确的委托目标类型下转换为无捕获函数指针，包含普通重载、泛型推断和显式方法类型实参。

```csharp
static System.Func<int, int> Identity<C>() where C : IFactory<C> => C.Echo;
```

目标形参、参数模式、返回类型及返回模式必须精确匹配，沿 [RFC 0144](0144-method-group-inference.md) 推断方法类型参数。具体化保留所选接口声明和方法实参，不重新选择实现的额外重载。委托表示沿用非空 Copy 函数指针，不分配包装对象。

## 所有权、借用与生成代码

普通值、拥有参数／结果、in／ref／out 及引用／视图返回沿既有模板与资源规则。借用返回须由接口以 return 目标的 BorrowedFrom 声明来源；来源按显式形参位置匹配实现，没有隐含 this 来源。实现可以收窄来源，不能扩展到契约之外的输入。

委托借用结果沿 [RFC 0149](0149-delegate-borrowed-results.md) 检查，选中实现仍须满足目标委托的来源声明。无约束拥有值重复消费、局部来源逃逸、活跃借用下来源替换和只读违规继续拒绝；接口约束不赋予 Copy 能力。

调用复用普通 HirCall／LirCall，方法组复用 HirFunctionAddress；具体化生成实现的直接调用或函数地址。不增加接口对象、动态方法表、装箱、运行时泛型字典或调用包装层，具体对象布局保持原字段表示。这是代码生成结构契约，运行性能和内存仍须以 Rust 主对照实测验收。

## 边界、验证与示例

静态抽象 get 属性见 [RFC 0171](0171-static-abstract-interface-properties.md)，静态抽象运算符见 [RFC 0173](0173-static-abstract-interface-operators.md)；static virtual／默认接口实现、显式接口实现、动态接口值、无关接口同名组合并及跨包泛型 IR 仍未开放。普通静态属性与实例接口属性继续沿各自既有范围。

StaticInterfaceMethodTests 覆盖固定 Roslyn C# 12 共享值、独立 HIR 分配／释放计数、LLVM 生成、继承、重载目标保持、泛型拥有者、类型名称遮蔽、具名／默认值、引用／视图及方法组。少量 Dev／Release 原生执行检查工厂、引用写回、泛型委托及额外重载；这些检查不替代完整语言或性能验收。

可运行代码见[静态抽象接口方法示例](../../examples/static-interface-methods/README.md)。实际短验证范围和失败修正见[进度](../进度.md)。
