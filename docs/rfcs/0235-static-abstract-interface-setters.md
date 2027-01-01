# RFC 0235：静态抽象接口 setter

状态：原型。接续 [RFC 0171](0171-static-abstract-interface-properties.md) 的静态抽象 getter、[RFC 0233](0233-interface-setters.md) 的接口写绑定，以及 [RFC 0226](0226-property-setter-bodies.md) 至 [RFC 0229](0229-property-coalescing-assignment.md) 的用户访问器调用。

## 声明和实现

普通／泛型接口支持无函数体的 `static abstract` set-only 和 get/set 属性，访问器顺序不影响语义。

```csharp
interface IThreshold
{
    static abstract int Value { get; set; }
}

struct Threshold : IThreshold
{
    public static int Value
    {
        get => 3;
        set { }
    }
}

static int Apply<C>() where C : IThreshold => C.Value += 4;
```

static 必须同时声明 abstract。实现须为 public static 用户属性，值类型、参数及返回方式精确匹配；set-only 契约可由只有 setter 或含 getter 的实现满足，get/set 契约需要两个访问器。private/internal setter、实例成员、普通方法、字段、常量和不同值类型不能代替。

属性及访问器保持已有的声明检查：接口访问器不能含函数体、属性标注或收窄修饰符；静态 init、静态索引器、static virtual、默认／显式接口实现继续未开放。静态自动属性和可变静态字段仍无存储实现。本 RFC 的 setter 沿既有函数体执行，不合成 backing field 或全局根。

## 查找、调用和具体化

通过受约束的类型参数写入，例如 `C.Value = input`。接口继承、菱形去重、派生按名遮蔽及无关约束同名歧义沿既有接口规则。派生 get-only 不自动获得祖先 setter；实现端额外 setter 也不能扩展开放模板的只读契约。类型参数优先于同名普通类型，未约束参数不能借普通类型的 setter 绕过检查。

开放体保存选中的接口写契约，具体化分别恢复 getter／setter 的实际直接调用。读写绑定独立，更新配对同一声明的两个访问器；封闭拥有类型中的泛型方法继续保留原契约及词法环境。自动实例属性、实例 init 和其他静态方法／委托 getter 保持原路径。

静态抽象 setter 不能通过接口名或 using static 接口直接调用。set-only 属性不能读取、调用成方法或转换为方法组；属性名不能提供方法类型实参。普通具体类型的直接静态 setter 调用保持可用，和约束调用复用同一实际实现。

## 值、更新与拥有权

支持简单赋值、既有 Copy 类型的复合赋值／前后置增减，以及显式可空值的 `??=`。简单赋值不读取 getter；Copy 结果在调用前保存快照，setter 修改其局部 value 不改变赋值表达式结果。

更新沿已有静态属性路径：先读取 getter，再求右侧并调用 setter；getter／setter 各在需要时求一次。后置返回旧值，前置及复合赋值返回新值。`??=` 非空分支跳过右侧和 setter。计算 getter 的后续返回由函数体决定，不承诺赋值后保存新值。

拥有参数只移动一次，访问器可以继续转交或释放。拥有简单赋值及合并赋值结果必须整体丢弃，不能因接口静态分派获得隐式复制；开放泛型不获得 Copy 或默认值能力。借用类型 setter、拥有类型的其他复合更新及现有借用／来源逃逸限制保持。

最终 HIR 只含具体访问器调用，不含接口类型或约束函数；不增加装箱、方法表、泛型运行时字典、属性缓存或全局存储。getter／setter 没有接收者，实际 setter 只有按值 value 参数。

## 验证边界

直接相关的短验证覆盖静态 set-only／get-set、Copy 快照和更新、空值短路、拥有输入及资源释放、泛型接口／拥有者、继承与遮蔽、类型名碰撞和非法开放体。共同 C# 子集使用项目固定 Roslyn C#12 执行差分，结合 HIR 解释资源计数、LLVM 生成、实际访问器身份检查及少量限时 Release 原生正常／失败用例。

示例见[静态接口 setter](../../examples/static-interface-setters/README.md)，实际验证、失败与修正见[进度](../进度.md)。不以这些功能检查替代 Rust 主对照的性能、内存或编译速度验收。
