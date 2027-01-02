# RFC 0205：全局命名空间导入

状态：原型。接续设计第 4.1 节的命名空间与 `using` 语法，使多个 `.sp` 文件共享命名空间导入。

## 声明与范围

```csharp
// Imports.sp
global using Models;
global using global::Operations;
namespace Models { public struct Item { public int Value; } }

// Program.sp：与 Imports.sp 一起编译
static class Program
{
    static int Main()
    {
        Item item = new() { Value = 7 };
        return item.Value;
    }
}
```

`global using Namespace;` 只允许出现在编译单元，且必须早于同文件的普通 `using`，不能放在块状或文件作用域命名空间内部。同一次 `Compilation` 的全部输入共享全局导入，不受输入文件顺序影响；不同编译之间不共享状态。重复全局导入或全局／普通重复导入去重，不制造额外歧义；重复导入的 C# 警告当前不复现。

目标必须是本次源码声明或编译器已有的内建命名空间。内建集合包含 `System`、`System.Collections`、`System.Collections.Generic`、`System.IO`、`System.Buffers`、`System.Buffers.Binary`、`System.Runtime`、`System.Runtime.CompilerServices`、`System.Runtime.InteropServices`、`Sharpest`、`Sharpest.Collections` 和 `Sharpest.CompilerServices`。接受命名空间不表示其中任意 BCL 类型或成员都可用。全局导入不自动读取文件、加载程序集、引用包或创建运行时依赖。`global::` 显式从根解析；全局导入彼此不影响各条 `using` 指令目标的解析。

命名空间内声明或全局／普通顺序错误报 `SHP1004`。类型目标报 `SHP1004`，未知命名空间报 `SHP1002`；诊断保留指令所在文件路径。全局及普通形式的命名空间／类型别名按 [RFC 0206](0206-using-aliases.md) 接续；静态导入按 [RFC 0207](0207-using-static.md) 接续；`using unsafe` 继续报 `SHP0002`。

## 类型与扩展方法查找

类型参数和已有嵌套类型规则先行。名称按最近命名空间、隐含父命名空间、外层声明直至编译单元逐层解析；每层先查直接声明的类型，再查该层导入。同层导入提供多个不同类型时立即报 `SHP1007`，不会按声明顺序挑选或回退外层。

编译单元的普通导入与全部全局导入位于同一层。更内层命名空间中的直接类型或普通导入优先；同层直接类型优先于导入。普通导入仍限定在其文件与词法命名空间声明，不会传播到其他文件或同名命名空间的其他声明。普通导入的相对名称按所在命名空间向外查找，`global::` 跳过相对查找。

命名空间导入只暴露其中的类型，不引入子命名空间。例如 `using A;` 不使 `A.B.Item` 自动成为 `B.Item`；已导入类型的嵌套枚举或委托仍可写作 `Outer.Kind` 或 `Outer.Read`。泛型模板、类型实参、约束、委托、常量与 `nameof` 中的类型名称复用这一查找。

扩展方法按 [RFC 0119](0119-extension-methods.md) 和 [RFC 0160](0160-extension-method-overloads.md) 继续使用现有接收者形状、候选层及重载规则；编译单元层新增全部全局导入。当前候选层的其他实参不匹配时仍不回退外层，不借此扩张为完整 C# 扩展适用性查找。

编译器已有的短属性名称 `MethodImpl`／`MethodImplOptions`、`ReadOnlyReceiver` 和 `BorrowedFrom` 可以使用对应命名空间的全局导入。各属性原有的参数、遮蔽识别和借用契约检查继续适用；不将这一入口视为完整元数据属性绑定。

## 实现与边界

前端先收集全部文件的全局导入，在源码类型及命名空间登记后验证目标，再绑定签名、泛型与方法体。类型和扩展方法共享词法命名空间层级及导入解析。全局集合属于单个前端实例，不进入 HIR、LIR、LLVM、ABI 或目标程序，不增加目标端导入表、动态查找或对象分配。

所有权、确定赋值、访问控制、只读接收者及借用来源检查沿既有规则执行。导入名称不复制拥有值、不恢复已移动值，也不开放私有成员。普通／全局命名空间目标的声明位置绑定与未使用指令校验见 [RFC 0208](0208-namespace-import-targets.md)。完整 BCL 元数据命名空间解析与跨包自动导入仍待实现。

## 验证

共同子集使用项目固定的 Roslyn 4.14.0、C# 12 实际执行或错误诊断对照，正例交换两个输入文件的顺序，结合独立 HIR 执行、分配／释放数量及 LLVM 发射。负例覆盖非法目标／位置／顺序、同层类型和扩展歧义、子命名空间边界、普通导入跨文件泄漏、编译间状态隔离、未赋值、已移动值及私有访问；编译器属性另外检查借用契约和 NoInlining 标记。

可运行示例见 [global-usings](../../examples/global-usings/README.md)，实际短测范围与失败修正记录见[进度](../进度.md)。这是编译期名称绑定功能；相关语义与单次原生运行不替代 Rust 性能／内存、编译速度或完整语言验收。
