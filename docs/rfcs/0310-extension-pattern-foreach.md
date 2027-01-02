# RFC 0310：扩展GetEnumerator与同步foreach

状态：已实现源码扩展方法作为同步foreach入口。扩展[基本模式](0307-pattern-foreach.md)、[接口约束枚举](0308-constrained-pattern-foreach.md)及[引用Current](0309-reference-current-foreach.md)，复用[源码扩展查找](0119-extension-methods.md)、[扩展重载](0160-extension-method-overloads.md)和现有可选／params参数规则；对应根设计第8.3节静态枚举器及C#迁移目标。

## 入口选择

当来源没有可用的public、无显式参数、非泛型实例GetEnumerator时，foreach查找当前词法作用域可见的扩展GetEnumerator。已支持的实例或接口约束入口优先；一旦选定该入口，其返回类型或枚举器形状不合法就报错，不改选扩展。带必需参数的实例方法不能单独构成原有模式，可回退扩展。

~~~csharp
struct Numbers { public int Count; }
static class Extensions
{
    public static Cursor GetEnumerator(this in Numbers source)
        => new Cursor { Count = source.Count };
}
~~~

扩展查找沿已有规则：最近命名空间直接声明、该层普通／全局using及using static导入，再逐层向外。首个包含接收者形状候选的层中合并可访问声明，再检查无显式实参的调用形状、泛型推断和约束；该层全部不适用时仍不回退外层，这是既有扩展查找边界，不宣称完整C#适用性查找。

全部泛型参数须从接收者推断；结果类型、Current和循环变量类型不参与推断或消歧。复用普通重载比较，支持同名普通／泛型方法、按值与省略in接收者、可选参数及空params数组。歧义报SHP3054，缺少适用入口报SHP3017；最终选定的方法仍须按值返回非接口命名枚举器或具有相应接口约束的类型参数，借用聚合返回见[RFC 0311](0311-borrowed-pattern-foreach.md)，MoveNext和Current沿既有模式检查。

扩展入口支持命名class／struct、泛型拥有者、类型参数、标量和枚举来源。数组、List、Span／ReadOnlySpan和OwnedIterator继续优先使用内建遍历，扩展不能覆盖它们；string继续要求显式字节视图或Unicode解码。借用聚合的按值扩展来源与枚举器见[RFC 0311](0311-borrowed-pattern-foreach.md)，显式in/ref聚合句柄仍未开放；接口值继续在范围之外。

## 接收者、模板和资源

扩展入口接受按值或this in接收者。与当前实际C#编译器保持一致，this ref GetEnumerator即使面对来源局部或字段，也不能用于foreach隐式入口，选中时报SHP3004；不为绕过该错误改选较差重载。显式扩展方法调用继续沿原有规则。

来源表达式只绑定、求值一次；无稳定位置的来源保存为循环私有局部，生命周期覆盖循环。按值接收者遵守普通静态函数参数规则：Copy值复制，拥有来源移动，调用后不能再使用被移走位置。this in建立只读借用，入口不能借此消费来源；没有新增隐式克隆、引用计数或共享所有权。GetEnumerator返回借用来源的枚举器按[RFC 0311](0311-borrowed-pattern-foreach.md)传播完整来源集合。

开放函数体保存选中的扩展FunctionSymbol身份，包含宿主和原始重载；具体化只替换类型并实例化同一声明，不因实际类型新增实例成员、更具体扩展或内建数组／字符串分派而重选。因此，开放体已选扩展时，即使实参后来是数组或字符串，仍走该扩展；前述内建优先规则用于直接按已知来源类型绑定的循环。来源、枚举器和Current的接口契约仍分别记录，扩展选择不覆盖同一语法位置的其他隐式角色。泛型返回的受约束枚举器继续按已选MoveNext／Current契约静态映射实现。

调用直接构造已有HirCall，按值转交或建立in借用，省略参数和空params沿既有表达式／资源模型。枚举器、拥有元素、ref／ref readonly元素以及解构头部的正常结束、continue、break和return清理保持原规则。没有新增HIR／LIR指令、扩展注册表、动态分派或转发包装对象；用户枚举器和params数组自身的分配由其数据模型决定，不能概称全部扩展遍历均无分配。

## 验证与范围

短验证核对实际C#共同值、实例优先／参数不适用回退、标量／枚举、词法与静态导入、开放模板选择、泛型拥有者及受约束枚举器、可选参数、params、只读／按值入口、解构、来源副作用、拥有移动、引用元素写回和提前清理。this ref负例同时确认C#给出CS1510；一个release原生用例核对拥有来源转交、只读来源读取和实际元素地址写回。实际批次及失败修正在[进度](../进度.md)。

示例见[extension-pattern-foreach](../../examples/extension-pattern-foreach/README.md)。借用聚合枚举器已按RFC0311接通；接口值／动态IEnumerable、异步、继承查找、ref解构头部与struct释放钩子仍独立推进；本功能没有扩大List构造、AddRange或集合表达式来源。没有进行全仓回归、旧原生矩阵、长性能校准、RSS或Rust计时；局部语义通过不等于Rust性能、内存或编译速度验收。
