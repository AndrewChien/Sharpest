# RFC 0206：命名空间与类型别名

状态：原型。接续设计第 4.1 节与 [RFC 0205](0205-global-namespace-imports.md)，减少现有代码中的命名空间、长类型名和构造泛型改写。

## 语法与目标

```csharp
using M = Models;
using Number = int;
using IntBox = Models.Box<int>;
using Pair = (int Left, int Right);
global using Items = System.Collections.Generic.List<int>;
```

支持普通和全局的 `using Alias = Target;`。目标可以是源码／当前内建命名空间，或现有类型系统可以绑定的类型；包括已有标量、数组、元组、可空值、构造泛型、枚举、记录、委托、拥有 class／struct、集合和借用视图。别名不是新类型：原类型身份、元组元素名、泛型实例、布局、转换、约束及所有权规则保持。别名也可以命名静态类或接口，但不能因此创建静态类值或动态接口值。

别名目标使用声明位置的类型和命名空间环境，不使用调用方的泛型类型参数。相同目标沿已有类型具体化缓存复用；没有运行时别名对象、查找表或包装调用。编译期解析或提前具体化的成本仍属于前端，不由此声称编译速度已经达标。

目标必须在声明时合法；即使别名没有使用，也检查未知名称、不支持的类型语法、构造泛型约束及私有嵌套枚举／委托访问。不能直接把可空引用类型作为别名目标，例如 `string?`、`List<int>?` 或拥有 class 的 `Node?`；可空值类型 `int?` 可以命名。数组或元组内部允许的类型仍按各自既有规则检查。

## 作用域和指令目标

普通别名只影响自身编译单元，或所在词法命名空间声明及其内部成员；它不传播到另一个文件或另一处同名命名空间声明。全局别名在同次编译的全部输入中生效，不受输入顺序影响，不跨编译保存。全局别名沿用全局指令的位置及顺序限制。

同层所有 `using` 的目标相互独立：普通／全局别名和普通／全局命名空间导入，都不能为该层另一条指令提供目标名称；源码直接声明的命名空间和类型仍可使用。内层指令可以使用外层声明中的普通／全局别名或导入：

```csharp
using M = Models;
namespace App
{
    using I = M.Item; // 使用外层别名
}
// 同层 using I = M.Item; 则不能通过上面的同层 using M 解析。
```

同一作用域重复声明别名报 `SHP1003`，包括全局与编译单元普通别名重名；不同文件的普通别名互不冲突，内层普通别名可遮蔽外层别名。类型参数和已有嵌套类型查找先行，其余按命名空间从内到外逐层查找。别名不隐式导入目标命名空间的成员，也不能给构造类型别名再提供类型实参。

别名与同层直接类型或命名空间同名时，在实际使用普通名称时报告 `SHP1007`；保留未使用别名时可不触发该冲突的共同语义。更内层的类型或命名空间可以遮蔽外层别名。已确定内层名称后，不因后缀不存在而退回外层的同名别名。

## 点号、双冒号与成员

命名空间别名可写作 `M.Item` 或 `M::Item`，也可限定构造泛型。`::` 显式选择可见的命名空间别名，允许绕过同名变量或命名空间声明；类型别名不能位于 `::` 左侧，违反时报 `SHP1004`。`global::` 始终指定根命名空间，不解析为名叫 global 的 using 别名。

类型别名可在既有类型位置使用，也可用点号访问已有静态方法、属性、常量、枚举成员、方法组和受支持的嵌套类型。构造泛型别名中的目标参数固定；外层泛型方法和局部函数继续使用该固定目标。`nameof(Alias)` 返回源码别名本身；名称仍须可绑定，查询不读取或消费拥有值。单独的 `nameof(M::Item)` 沿 C# 共同语法拒绝，普通点号形式可用。

命名空间别名可限定当前内建泛型的命名空间，如 `S.ReadOnlySpan<int>`、`G.List<int>` 和 `S.Action`。类型别名也接入视图 `Empty`、Sharpest 的 `Option`／`Result` 工厂和 UTF-8 `string.FromUtf8`；它们继续使用已有表示与返回契约，包括 `FromUtf8` 返回 `Result<string,int>`。针对字符串类型别名，前端在需要 FromUtf8 时保守准备已有 UTF-8 校验源码，不增加新的运行时模型。

命名空间别名可以限定已有 `MethodImpl`／`MethodImplOptions`、`ReadOnlyReceiver` 和 `BorrowedFrom` 编译器名称；属性参数和借用契约继续检查。内层 `using` 可通过外层命名空间别名导入扩展方法，扩展候选层及适用性边界保持 [RFC 0119](0119-extension-methods.md) 的规则。

## 边界与验证

别名不会使完整 BCL 元数据变得可用，例如原本不能绑定的外部类型和成员仍不支持。静态导入按 [RFC 0207](0207-using-static.md) 接续；`using unsafe`、指针／函数指针、extern alias 和泛型别名声明尚未开放。编译器属性的类型别名不替代完整属性元数据绑定；本 RFC 接通的是命名空间别名限定。原本按专门语法形状限制的声明入口仍保持各自契约，例如枚举底层类型、受限索引器签名和记录特殊方法识别，不由普通类型位置通过便推定这些入口全部开放。

短测使用固定 Roslyn 4.14.0、C# 12 对照共同结果及非法语义，并交换两个输入的顺序；独立 HIR 执行核对分配／释放并发射 LLVM。另检查作用域隔离、源路径诊断、私有访问、未赋值、已移动值、编译器属性借用契约及 Sharpest 专用工厂。相关回归保留数组／可空包装、泛型类型、命名空间、扩展和字符串路径，排除原生矩阵与长时间基准。

可运行[组合示例](../../examples/using-aliases/README.md)覆盖全局／普通别名、构造泛型、元组、命名空间限定及已有静态工厂。实际失败、修复和验证范围见[进度](../进度.md)。这项编译期功能不替代 Rust 性能／内存、相对 GC 速度或完整语言验收。

参考入口：[using 指令](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/keywords/using-directive)、[命名空间与 using 别名规范](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/language-specification/namespaces#1462-using-alias-directives)及 [C# 12 类型别名提案](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/proposals/csharp-12.0/using-alias-types)。共同子集的具体接受／拒绝结果以项目固定 Roslyn 的实际探针和测试为依据。
