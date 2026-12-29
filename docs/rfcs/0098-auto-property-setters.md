# RFC 0098：自动属性 setter 与拥有投影

状态：原型。扩展 RFC 0058、0072、0097；用于实体映射与计数模型常见的 C# `get; set;`、`get; private set;` 写法。

## 声明和访问

普通／泛型 class、非 readonly struct 可以声明按值、同时带自动 get 和 set 的实例属性，访问器顺序任意。属性访问性支持 public／internal／private（省略为 private）。setter 可以省略修饰符，或以 private 收窄 public／internal 属性、以 internal 收窄 public 属性。显式同级／更宽访问修饰符、getter 修饰符、访问器属性标注、静态／ref 属性、显式接口实现和混合自动／用户访问器仍拒绝；声明初值由 [RFC 0100](0100-member-initializers.md) 扩展；get/init 由 [RFC 0099](0099-init-properties.md) 扩展。readonly struct／record／借用聚合不因此获得可写属性。

```csharp
class Counter {
    public int Value {get; private set;}
    public void Add(int n){Value+=n;}
}
struct Entity {public int Id{get;set;}}
```

属性依旧在声明位置占一个字段，不合成用户 getter／setter 调用、装箱、方法表、对象头、隐藏指针或运行时访问标记。访问权限在本类型原始定义中检查，泛型具体化不能绕过 private setter。

## 读写与求值

读取继承 RFC 0097：Copy 值为快照，拥有值为来源的深只读投影；属性不暴露 ref／in／out、ref local／return 位置。public Copy 自动属性可实现仅 get 接口，接口契约不因具体属性有 setter 获得写能力。拥有／无 Copy 证明的开放泛型返回仍不能实现按值接口 getter。

赋值、复合赋值、前后缀增减可以使用 setter。先求接收者并保留实际目标位置；复合赋值读取旧值，再求右侧，各求值一次。右值求完后释放被覆盖的旧拥有值，再安装新值；沿用字段赋值的地址保留规则，不能在右侧使 class／序列目标地址失效。class 临时拥有者可以作为 setter 接收者，寿命保持到完整表达式结束；struct 接收者须为稳定可写位置，不能写 Copy 属性返回的结构体快照。

Copy 赋值结果是值快照。拥有属性的赋值结果与 getter 一样仅供共享读取，不能把 `(owner.Item=new Leaf())` 当作可移出的位置、可写视图或隐式共享所有者。拥有属性之间按值赋值、自赋值和从属性按值消费仍拒绝；如需转交资源，使用显式拥有 API。允许从属性读取标量、构造独立新拥有值后交给 setter。

对 owning class 的 in 借用、readonly 字段、拥有属性投影、readonly struct 方法和迭代 struct 位置继续冻结 setter；setter 可访问不等于接收者可写。活跃只读投影或借用视图阻止替换其来源属性，最后使用后可替换。

## 初始化与资源

没有显式构造时沿用完整对象初始化器规则；可默认属性取得逻辑默认值，其余拥有属性必须在 new 时初始化。声明显式构造后，构造必须在每条正常返回路径完成所有必需拥有叶，对象初始化器不能补救不完整构造。get/set 属性可在构造后由对象初始化器覆盖，须核对 getter 与 setter 权限并释放旧值。

构造中的直接属性目标沿用逐叶初始化检查；自动属性不包含用户代码，因此不要求先初始化其他无关属性。普通实例方法和计算 getter／setter 仍按完整 this 契约处理。无新增运行时初始化标记、GC、RC 或异常展开；panic／OOM 保持终止语义。

## 验证

覆盖同源码 C#、HIR、O0／O2 原生结果、class／struct／泛型、权限、临时接收者、复合运算顺序、默认与必需拥有叶、对象初始化器覆盖、深只读与借用来源、拥有赋值结果，以及实际分配／释放轨迹。接入真实 CSV 实体映射，保留失败／提前结束的资源释放。Rust 是完整返回值、实际布局、资源与生成代码的主对照；等价字段 Sharpest 隔离属性语法成本，局部代码相同不替代吞吐、RSS 与编译速度验收。
