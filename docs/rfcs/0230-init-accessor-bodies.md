# RFC 0230：用户 init 访问器函数体

状态：原型。扩展 [RFC 0099](0099-init-properties.md)、[RFC 0226](0226-property-setter-bodies.md) 和 [RFC 0228](0228-property-object-initializers.md)，支持带函数体的实例 init 访问器。

## 声明和调用

普通／泛型 class、可变及 readonly struct 的按值属性支持 `init { ... }` 和 `init => expression;`。可以只声明 init，也可与带函数体的 get 配对，访问器顺序任意。用户索引器支持同样的形式；多参数、其他按值类型及具名实参按 [RFC 0231](0231-indexer-arguments.md) 处理。隐式参数 value 与属性类型相同，按值传入，访问器返回 void；名称冲突、访问范围及 private/internal 缩窄规则沿用用户 setter。

用户 init 与自动 init 分别表示：前者复用直接 setter 函数调用，不创建隐含 backing field；后者继续使用字段布局。泛型 getter 返回仍须满足已有的 Copy／拥有返回规则。public getter 可实现现有只读接口契约，接口 init 及泛型对象初始化另见 [RFC 0234](0234-interface-init-initializers.md)。

~~~csharp
class Settings
{
    public readonly int Stored;
    public int Value { get => Stored; init => Stored = value; }
    public Settings() { Value = 1; }
}
Settings settings = new() { Value = 7 };
~~~

## 初始化阶段权限

init 调用只允许在以下位置：

- 可访问的对象初始化器，包括普通方法内新建对象时的初始化项。
- 本类型实例构造函数的直接 this 目标，包括隐式成员名、`this.Member`、`this[index]` 和无语义变化的括号。
- 本类型其他用户 init 体中的直接 this 目标。

构造函数和 init 体内可沿现有 Copy 更新规则对直接 this 的用户 init 属性执行复合赋值、增减或适用的 `??=`。其他实例、this 的别名、普通方法、局部函数和 lambda 不获得初始化写权限；后续普通赋值或更新报告 SHP3051，普通只读及地址保护诊断仍可同时存在。权限不会沿参数、引用或闭包传递。

用户 init 体可直接写本类型的 readonly 字段，也可设置直接 this 的自动 init 属性或调用其他用户 init。仅 get 自动属性仍只能由本类型构造函数写入。通过其他对象或别名写 readonly 字段仍拒绝。借用字段句柄的写入仍限定在原有构造初始化契约内，不因进入 init 体而开放重新绑定或改变借用寿命。

## 求值、完整对象和拥有权

对象初始化器继续按源码顺序处理字段、自动属性与用户访问器；下标、右侧和 init 调用依次各一次。构造及声明初值先完成，随后执行初始化项。重复具名成员拒绝，重复下标依次调用。普通 `=` 不调用 getter，Copy 赋值结果在调用前保存快照。

用户 init 沿普通 Ref 接收者契约调用，调用之前必须具备完整对象：所有必需拥有字段须经构造、声明初值或前面的显式字段初始化补齐。不能假定任意访问器会补齐尚未初始化的字段；对象初始化器也不能修复一个不完整的显式构造函数。该限制同样适用于构造函数内调用用户 init。

拥有参数仅转交一次，访问器可以保存、转交或释放。替换 readonly 拥有字段仍先求新值，再释放旧值并安装新值；readonly 不取消覆盖时的资源清理。任意用户 init 不保证保存参数，拥有赋值／合并赋值结果只能整体丢弃。当前活动借用、容器地址和接收者完整性规则保持；临时对象的视图不能逃逸。

## 实现与边界

前端在原有 setter 符号上单独记录 init 身份，绑定对应的访问器体并核对初始化上下文。直接 this 的字段写入复用原有初始化目标及普通存储、移动和清理；对象初始化器使用已有的完整对象局部与访问器调用序列。不增加 HIR／LIR 节点、运行时初始化标记、包装对象或动态分派。

静态 init、ref 返回属性的 init、访问器属性标注、显式 readonly 访问器声明、自动访问器与自定义访问器函数体混用、用户属性声明初值和一般嵌套成员初始化语法继续沿既有边界拒绝。索引器重载及选中声明后的 init 权限检查见 [RFC 0232](0232-indexer-overloads.md)。readonly struct 可以使用本 RFC 的 init 函数体，不因此获得构造阶段以外的写权限。

示例见 [用户 init 函数体](../../examples/init-accessor-bodies/README.md)。本功能不构成总体性能、内存或编译速度验收。
