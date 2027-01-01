# RFC 0228：对象初始化器中的用户 setter

状态：原型。扩展 [RFC 0226](0226-property-setter-bodies.md)，在普通／泛型 class、可变 struct 的对象初始化器中支持用户属性和索引器的 setter 调用；多参数及具名实参沿 [RFC 0231](0231-indexer-arguments.md) 按源码顺序求值。

## 语法与顺序

支持显式和目标类型 `new` 的简单成员赋值，例如 `new C { Value = expression }`、`new() { Value = expression }`。初始化项可以按源码顺序混合普通可写字段、已有自动 get/set 或 get/init 属性，以及带函数体的用户 setter。仅声明 set 的属性同样可用。用户 getter 不参与简单赋值。非静态用户索引器支持 `[index] = expression`，重复同一下标按顺序再次调用 setter；同一具名成员重复初始化仍报告 SHP1003。

沿用现有构造选择、参数求值和声明初值规则，先完成所选构造及其声明初值，再依次处理对象初始化项。每个下标、右侧和 setter 只执行一次；调用一个 setter 后，才开始下一个初始化项。字段在源码中的顺序不会因加入 setter 而改变。右侧仍在调用方词法环境绑定，获得目标成员类型的上下文转换；局部与成员同名时不改变左侧的成员绑定。

访问权限沿原有规则，支持 public/internal、合法的私有工厂和同一泛型定义内跨实例访问。静态属性、getter-only 计算属性、不可访问 setter、只读字段等仍不能经对象初始化器写入。属性不能因用于初始化而成为 ref/in/out 位置。索引器参数按 [RFC 0231](0231-indexer-arguments.md) 支持一个或多个按值参数及具名实参，拥有下标沿普通调用转交。

## 完整对象与拥有权

用户 setter 可以执行任意函数体，调用时按普通 Ref 接收者契约观察完整对象。因此，第一次用户 setter 调用之前，所有无默认值的拥有字段必须已经由构造函数、声明初值或前面的显式字段／自动属性初始化项补齐。否则报告 SHP3007，提示前移字段初始化或使用构造函数；不能假定 setter 一定会填充某个字段，也不能先传入无效句柄。

例如下列构造有效，setter 可以替换并释放旧资源：

~~~csharp
Box box = new() { Storage = new Leaf(), Value = new Leaf() };
~~~

若 `Storage` 没有默认值或声明初值，`new Box { Value = new Leaf(), Storage = new Leaf() }` 在调用 setter 时尚不完整，仍拒绝。构造函数已经完整初始化对象时，不额外限制初始化项顺序。

拥有参数仅移动一次，初始化器不消费或复制 setter 的赋值结果；setter 可以存储、转交或释放参数。后续普通字段、自动属性／init 属性的拥有覆盖继续释放旧资源。最终对象只转交一次，表达式结果被丢弃时沿正常完整表达式清理。新建对象仍是临时值，不能借此返回其地址或让底层视图逃逸。

## 实现

不含用户 setter 的构造保持原有 HirNewStruct／HirNewObject 路径。含 setter 时，第一次调用之前的字段初始化留在原构造节点，完整结果移入一个内部局部；其余初始化项按顺序形成 HirObjectInitialization 操作列表，复用普通字段写入与直接 setter 调用，最后将对象移出内部作用域。不增加对象包装、额外拥有对象分配、隐含 backing field、新 LIR 指令或运行库机制。

HIR 解释器、LIR 降低和借用来源遍历均接入该节点。内部拥有局部不会被当成可逃逸的借用来源；普通的构造、字段覆盖和参数清理仍由既有机制处理。

## 仍未开放

用户 init 函数体按 [RFC 0230](0230-init-accessor-bodies.md) 沿用本 RFC 的顺序、完整对象与拥有转交契约。接口 init 及泛型对象初始化由 [RFC 0234](0234-interface-init-initializers.md) 接续。用户 setter 的成员声明初值、接口静态 setter、访问器属性、readonly/ref 返回属性 setter、拥有类型的其他复合更新、解构写入和一般嵌套成员初始化语法继续沿既有边界拒绝。对象初始化项只支持简单 `=`；[RFC 0227](0227-copy-property-updates.md) 的复合更新和 [RFC 0229](0229-property-coalescing-assignment.md) 的 `??=` 用于普通表达式位置。

示例见 [setter 对象初始化器](../../examples/property-initializers/README.md)。本功能不构成总体性能、内存或编译速度验收。
