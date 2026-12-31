# RFC 0106：局部标量常量

状态：原型。使用 C# 的局部 const 声明语法，为已有标量常量求值器增加词法作用域中的常量名。

## 声明与求值

```csharp
const int Count = 3, Last = Count - 1;
const byte Expected = 7;
const bool Enabled = Count > 0;
const char Separator = ',';
const Kind Kind = Kind.Data;
```

支持 int、byte、char、bool，以及底层为 int／byte 的已有枚举。类型必须显式书写，每项都必须有编译期初值；多个声明项从左到右绑定，后项可引用已声明常量。局部 const 使用普通局部声明空间，不能与外层局部、参数、同一空间或嵌套空间中的声明冲突；不同同级块可使用相同名字。常量不在块外可见，不支持前向引用或循环依赖。switch 分支局部仍需要显式大括号。

初值复用已有标量求值器：整数／字符／布尔字面量、已声明局部常量、枚举成员、int／byte／char 的 MinValue／MaxValue、受支持的一元／二元／条件表达式、整数／枚举显式转换，以及 checked／unchecked 表达式。允许受支持标量的 default(T)，声明处允许带目标类型的 default。普通变量、函数／getter 调用、赋值和资源构造不能成为 const 初值；不能因某个分支未被选择而隐藏非常量表达式。

声明中的常量运算默认检查溢出，除非处于 unchecked 声明上下文或显式 unchecked 子表达式；内层 checked 表达式重新启用检查。溢出、除零、无初值或类型不匹配均拒绝编译。int 可接收 byte／char；byte 接收范围内的 int 常量；枚举接收同类型或受支持的整数零常量。char 不接受隐式 int 转换，其他枚举类型也不相互转换。运行期整数运算继续沿用现有语义。

常量使用保留声明类型与使用位置，供现有的 byte 常量窄化、枚举零转换、case／常量／关系模式、数组和 stackalloc 长度检查复用。C# 的同名枚举形式 const E E=E.A 可使用；若局部名与类型名相同且两者类型一致，成员形式 E.A 仍可指向枚举成员。无关类型的同名局部不能把该访问重新解释成枚举限定名。

## 表示与权限

局部常量仅保存在函数绑定器的声明空间和常量表中，不生成 HirDeclare、LIR 变量槽、运行期初始化、堆对象或释放动作；声明降低为 HirEmpty，读取生成带类型的 HirConstant，随后使用既有立即数操作数。无需增加解释器、所有权 IR 或 LLVM 后端的常量存储协议。

常量不是位置，不能赋值、增减、建立 ref／ref readonly 局部、return ref，或作为显式 in／ref／out 实参。按值读取可以复制，省略 in 时沿用既有只读临时规则。名为 _ 的已声明常量是普通常量，不能被当作 out 丢弃位置。未使用泛型模板仍检查 const 初值，具体化不能把模板中的普通参数变成编译期常量。

## 当前边界

成员 const 另见 [RFC 0107](0107-scalar-member-constants.md)，非空 UTF-8 string 常量见 [RFC 0108](0108-string-constants.md)。null 引用常量、nullable／聚合／类型参数常量、nameof／sizeof 或完整 C# 常量表达式集合仍未开放。现有受限常量求值规则继续适用；不把前端折叠或无局部槽视为整体 Rust 性能／内存验收。

示例与命令见[局部常量示例](../../examples/local-constants/README.md)。
