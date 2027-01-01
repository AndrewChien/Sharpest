# RFC 0099：init 自动属性

状态：原型。扩展 RFC 0058、0097、0098，将现有字段表示的自动属性写入权限限制在构造阶段。

## 声明和表示

普通／泛型 class、普通／readonly struct 支持按值、同时带自动 get 和 init 的实例属性，访问器顺序任意。声明初值由 [RFC 0100](0100-member-initializers.md) 扩展。属性访问性支持 public／internal／private；init 可省略修饰符，或以 private 收窄 public／internal、以 internal 收窄 public。不接受与属性同级或更宽的显式修饰符、getter 修饰符、访问器属性标注、静态／ref 属性与 get/set/init 混用。用户 init 函数体另见 [RFC 0230](0230-init-accessor-bodies.md)。位置记录的显式属性与接口 init 契约仍需后续设计。

```csharp
readonly struct Settings {public int Scale{get;init;}}
class Item<T> {
    public T Value{get;init;}
    public Settings Settings{get;private init;}
    public Item(T value){Value=value;Settings=new(){Scale=3};}
}
```

init 属性依声明顺序直接占一个字段，访问限制只在编译时检查，不合成用户 getter／setter 调用、对象头、隐藏指针或运行时构造状态。readonly ref struct 可以沿用既有合法字段类型和显式构造规则，仍不能使用对象初始化器或绕过借用寿命限制。

## 允许赋值的范围

对象初始化器可在可访问时赋值，包括普通方法内构造一个新对象；这不授予普通方法修改已有对象的权限。本类型实例构造函数及用户 init 体可使用直接 `Name` 或 `this.Name` 目标进行赋值、复合赋值和增减，允许无语义变化的括号。局部同名声明优先，其他实例、this 的别名及普通方法中的 this 都没有构造写权限；不通过任意别名传播“正在构造”的能力。

私有 init 的权限按原始类型定义检查，同一定义的不同泛型具体化沿用既有访问规则。对象初始化器同时核对属性和 init 的访问性。仅 get 属性仍只能在本类型构造中直接写入；普通 get/set 属性继续使用 RFC 0098 的一般可写规则。

## 初始化、覆盖和借用

默认值与必需拥有叶沿用现有构造契约：没有显式构造时，new 的初始化器须提供全部无默认值成员；有显式构造时，构造必须在每条正常返回路径完成初始化，对象初始化器不能补救不完整构造。允许完整构造后再用初始化器覆盖 init 属性。先求新值，再释放被覆盖的旧拥有值，最后安装新值；赋值目标与右侧各求值一次。

读取继承自动属性规则：Copy 为值快照，拥有值及构造内拥有赋值结果仅为深只读投影；属性不提供 ref／in／out、ref local／return 地址，也不能从中移出资源。活跃视图阻止替换其来源，即使替换发生在构造内部；视图最后使用后恢复权限。默认／分支／提前返回初始化、整个 this 的完整性、别名与资源清理由现有分析检查，不增加运行时初始化标记、GC、RC 或异常展开。

public Copy init 自动属性可以实现既有只读接口 getter；不因此给接口增加写能力，拥有返回仍须遵守模板的 Copy 证明。对象完成后，整体拥有者可以移动或替换，仍须等待借用结束。

## 验证

覆盖同源码 C#、HIR 与 O0/O2 原生结果，包含 class／struct／readonly／泛型、权限、括号、构造与对象初始化器顺序、拥有覆盖、深只读、借用来源及非法后续写入。四配置资源观察核对实际分配与释放顺序；独立 Rust 主对照检查完整返回值、实际布局和生成代码，等价字段 Sharpest 隔离属性语法成本。局部机器码相同不构成总体性能、内存或编译速度达标。
