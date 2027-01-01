# RFC 0201：编译期 nameof 表达式

状态：原型。将源码名称解析为已有 UTF-8 字符串字面量，扩展[字符串常量](0108-string-constants.md)，不增加运行时反射或新的 HIR／LIR 操作。

## 语法与名称范围

```csharp
int value;
const string LocalName = nameof(value);
const string FieldName = nameof(Item.Value);
Func<string> label = static () => nameof(value);
```

运算符接收一个无具名／引用修饰符的命名实体，输出最右侧名称的 ValueText；转义标识符 `@return` 输出 `return`，泛型类型 `Box<int>` 输出 `Box`，类型参数 `T` 在具体化后仍输出 `T`。不包含命名空间前缀或类型实参。

支持可见局部、参数、已声明的静态局部函数、类型参数、源码 class／struct／record／interface／enum／delegate 类型，以及源码字段、属性、方法组与枚举成员。成员可使用简单名称、类型限定或局部／参数接收者，命名链可经过字段或属性；`this` 仅能作为具有实例接收者的命名链前缀。静态上下文可用 `nameof(Item.Value)` 命名实例字段，不创建 Item。

类型和命名空间采用现有类型查找环境及已登记的源码命名空间；预置 System、System.Collections、System.Collections.Generic。现有 List／Span／ReadOnlySpan／Func／Action 的泛型类型拼写可作为类型名称。`global::` 可用于命名链前缀，例如 `nameof(global::Item.Value)`；固定 C#12 不允许以整个别名限定名称 `nameof(global::Item)` 作为操作数。

字段、属性和方法使用源码声明进行前向查找，因此成员常量可在字段／方法尚未完成值绑定时引用其名称。方法组无须选择一个运行时签名，只要至少一个重载可访问；不能给方法组显式附加类型实参。私有访问仍按现有类型定义身份检查，不会因不执行操作数而绕过权限。

## 不求值及所有权

名称绑定使用不含可执行 HIR 的描述符，不走普通表达式读取、调用、赋值、借用或捕获路径。局部或参数可以尚未赋值；链中 getter 不运行。操作数不能包含调用、构造、索引、算术、条件访问或无名称的括号表达式。

`nameof` 可以命名已移动的位置，也可以在无捕获 lambda／匿名方法中命名可见的外部局部；这些操作不读取值、不恢复移动状态、不延长借用或建立闭包环境。后续普通读取、写入和调用仍接受已有确定赋值、捕获、移动及借用检查。

局部与成员 `const string Self = nameof(Self)` 均不构成值循环；`const string First = nameof(Second), Second = nameof(First)` 同样只查询声明。不会为取得名称而求成员常量的值。普通字符串赋值后的变量仍是拥有值，不能由此变成 Copy。

## 上下文、遮蔽与表示

结果可进入普通表达式、局部／成员 const string、已有字符串拼接／常量插值、默认参数和字符串模式。每次读取直接展开为 HirStringLiteral，复用 UTF-8 内容去重和只读全局数据，不申请可释放文本缓冲区。只含 nameof、没有字符串类型或字面量的程序也会启用现有文本运行时；这不意味着整个程序没有其他分配。

`nameof` 是上下文名称。若当前作用域已有同名局部、局部函数、成员、类型／类型参数或命名空间，调用沿现有普通调用解析，即使参数不匹配也不会回退为运算符。转义拼写 `@nameof(...)` 始终使用普通调用路径。

## 当前边界

这不是完整 CLR 符号模型。外部元数据成员（例如 `nameof(string.Length)`）、泛型约束上的成员名称、源码中未显式声明的记录合成方法、跨包元数据、using 别名及完整命名空间导入规则尚未开放。内建容器的类型名称不等于已开放其全部成员名称。属性实参的独立契约解析尚未接入 nameof，不能据此扩展 BorrowedFrom 等属性接受的语法。

解析仍固定为 C#12；不开放后续版本的未绑定泛型 nameof 或其他语法。未支持的名称必须诊断，不能只截取最后一个 token 并忽略符号存在性。

## 验证

使用固定 Roslyn4.14.0、C#12实际编译／执行检查共同正例和非法操作数、可访问性、方法组及普通调用遮蔽；结合解释结果、资源计数和 LLVM 发射检查。一个代表性程序的 nameof 版本与等值字符串字面量版本须生成相同 LLVM IR，并执行一次限时 Release 原生示例。

示例见 [nameof](../../examples/nameof/README.md)，实际范围与失败修正记录在[进度](../进度.md)。这些检查不替代 Rust 性能／内存对照或完整语言验收。
