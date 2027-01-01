# RFC 0195：lambda 局部变量的自然 Func／Action 类型

状态：原型。扩展 [无捕获委托](0140-noncapturing-delegates.md) 与 [lambda 共同输入绑定](0191-lambda-result-arguments.md)，让局部 `var` 声明直接从 lambda 确定现有 Func／Action 类型，减少显式委托类型书写。

## 类型来源与入口

```csharp
var add = (int value) => value + 1;
var read = () => 7;
var work = static () => { };
var create = Leaf () => new() { Value = 7 };
```

入口为局部var声明的直接lambda初始化式，可以带外层括号；复用同一声明绑定路径的for初始化也支持。本RFC的Func／Action形参须显式写类型、按值传递；in／ref／out形参另按 [RFC 0198](0198-natural-reference-delegates.md) 合成委托；无参lambda天然满足输入完整性。结果可显式声明，或从表达式体／块体各return的自然公共类型确定。无值体形成Action，有值体形成Func，最多16个按值输入；显式结果可以为new、null、default等提供上下文，隐式结果缺少自然类型时仍拒绝。

只有直接lambda初始化使用这个新增入口。局部var直接静态方法组的自然类型见 [RFC 0196](0196-natural-method-group-locals.md)。泛型方法直接类型参数的按值实参可按 [RFC 0197](0197-natural-function-arguments.md) 使用自然函数类型；分支及整个无目标元组的lambda自然类型联合推断仍待扩展；已有明确委托目标的回调绑定继续沿原规则。先保存推断出的委托局部，再放入元组或传给已有泛型API，不需要新增表示。

## 绑定与类型身份

未显式声明返回类型时，用明确的参数类型准备一次共同输入，保存自然HIR、局部作用域和out声明，再推断结果。选择现有内建Func／Action的缓存类型后，复用该输入完成实际函数体，不为推断建立第二个可取址函数。显式返回类型沿已有目标绑定，函数体只在实际类型下检查一次。

内建类型按实际类型符号身份和参数序列去重，因此var read=(int value)=>value可直接赋给Func<int,int>，也可作为已有委托值参与泛型方法推断。开放泛型中的参数身份和函数体已选调用保持；具体化不能重新选择内部更精确重载，同名但不同身份的开放类型参数不能混用缓存。

块体继续检查返回路径和确定赋值；void表达式体仍须为合法语句表达式。多参数、按值拥有结果、元组结果、条件／switch结果、块内局部和显式返回委托的嵌套lambda沿现有规则处理。lambda形参重复、遮蔽、捕获、未初始化读取和所有权违规照常拒绝，即使自然委托局部没有被调用。

## 表示与安全边界

结果仍为现有非空Copy函数指针，Windows x64大小8字节；不创建包装对象、捕获环境、类型元数据或运行时推断机制。按值拥有参数仍移动，拥有结果继续由调用方确定性释放。局部副本是相同函数指针的Copy，不能借自然推断获得共享拥有语义。

in／ref／out形参可按RFC0198形成合成委托；引用返回、借用视图或ref struct返回仍须显式用户委托及必要BorrowedFrom契约。可选参数按 [RFC 0199](0199-natural-optional-delegates.md) 形成合成委托；自然入口的 params 数组按 [RFC 0257](0257-parameter-arrays.md) 保留标记并形成合成委托，参数属性仍未开放。Func借用返回的既有限制保持。带输入的隐式形参不能凭空推断；匿名方法按 [RFC 0200](0200-anonymous-methods.md) 使用完整参数列表复用自然类型；省略参数列表仍须明确目标。捕获、async、多播和委托变型仍未开放。

## 验证

固定Roslyn C#12实际编译／执行与HIR值对照检查共同语义，结合分配／释放、只生成一个实际lambda、复用Func类型及单指针布局、LLVM、非法签名和安全负例。少量限时Dev／Release原生执行覆盖拥有值返回。可运行例子见[自然lambda局部变量](../../examples/natural-lambda-locals/README.md)，实际批次与失败修正记录见[进度](../进度.md)。不以此代替运行性能、内存或编译速度验收。
