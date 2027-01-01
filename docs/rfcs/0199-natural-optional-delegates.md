# RFC 0199：自然委托的可选参数

状态：原型。扩展 [lambda自然类型](0195-natural-lambda-locals.md)、[静态方法组自然类型](0196-natural-method-group-locals.md)、[泛型函数实参](0197-natural-function-arguments.md)及[引用参数合成委托](0198-natural-reference-delegates.md)，复用[委托默认实参](0150-delegate-optional-arguments.md)的调用展开机制。

## 声明与调用

```csharp
var read = (int item = 7) => item;
read();
var advance = (ref int item, int increment = 4) => item += increment;
var callback = Keep((int item = 7) => item);
```

已有自然入口支持具有明确形参类型的可选lambda，包含普通／static、表达式体／块体、显式按值结果和in／ref／out混合签名。按值／in形参允许默认值；ref／out默认值以及可选形参后的必需形参报SHP3050。自然入口仍最多16个输入，结果仍须为非借用按值类型。

默认值在lambda声明位置绑定，允许已有标量／枚举／字符串常量、可空常量、null及合法default／default(T)，可使用已声明局部const和可访问成员常量。默认值按语法节点缓存，探测自然类型和绑定实际lambda时复用，不从调用位置重新解析名称。显式委托目标下也检查lambda自己的默认值是否合法。

静态方法组保留声明的可选标记和默认值，要求参与自然签名的声明具有相同默认值；仍先检查声明签名一致性，再投影显式方法类型实参。局部泛型函数、泛型拥有类型及static abstract约束复用已有声明环境。经接口约束取得的方法组使用接口公共默认值，不改用实现自己的默认值。

## 类型身份与目标转换

没有引用参数和默认值时仍使用Func／Action；存在受支持引用参数或默认值时使用编译期合成委托。缓存身份由参数类型符号身份、传递方式、结果类型、可选标记和默认值共同确定，不包含形参局部名称或源码位置。

默认值按实际常量语义比较，包含整数转换、枚举、字符串内容、可空空值及default；例如int的0与default、可空的null与default、不同源码位置的同内容字符串可以复用类型。同签名lambda与方法组共享合成类型，不同默认值／可选标记则不能直接赋值。合成类型保留名义身份，不自动转成Func或同签名用户命名委托。

直接lambda仍可绑定已有明确委托目标；通过该目标调用时使用目标自己的默认值。lambda自己写的默认值不会为Func／Action增加省略参数能力，也不覆盖用户委托默认值。直接lambda赋值与已合成委托值的类型转换是不同入口。

匿名Invoke的形参名称沿RFC0198：单参数arg，多参数arg1、arg2等。显式实参按源码顺序求值一次，具名实参按已有参数位置重排，再补齐省略值；不创建减少参数数量的适配函数。

## 泛型、表示与安全

泛型替换递归替换合成输入和结果，同时重定型default(T)及依赖类型的空值，再取相同签名缓存。不能丢失可选标记、合并不同默认值，或落入Func／用户泛型委托的替换路径。省略值不单独为泛型方法类型参数提供推断依据。

默认值只保存在编译期签名表中，调用前沿已有默认实参规则展开。Windows x64仍使用8字节非空Copy函数指针，不增加包装对象、捕获环境、运行时字典、隐藏默认参数标志或新HIR／LIR操作。in只读、ref独占、out完整初始化及拥有值移动／确定性释放规则保持。

params 数组及其合成类型身份由 [RFC 0257](0257-parameter-arrays.md) 扩展。参数属性、ref readonly参数、引用视图句柄、自然引用／借用返回、捕获及一般联合自然类型推断仍待扩展。引用／借用返回继续要求显式用户委托及必要BorrowedFrom契约。Sharpest已有字符串和默认初始化迁移边界仍适用。

## 验证

固定Roslyn C#12实际编译／执行检查共同值、合成身份、目标默认值和非法转换，配合HIR值与资源计数、LLVM、相同显式／省略调用IR及指针布局检查。单个限时Release原生示例覆盖组合调用。实际批次、失败修正与范围见[进度](../进度.md)，示例见[自然可选参数委托](../../examples/natural-optional-delegates/README.md)。这些是功能验证，不代替Rust性能／内存或编译速度验收。

设计参考：[官方C#12 lambda／方法组默认参数提案](https://raw.githubusercontent.com/dotnet/csharplang/main/proposals/csharp-12.0/lambda-method-group-defaults.md)。共同语义仍以项目固定Roslyn4.14.0、C#12实际结果为验证依据。
