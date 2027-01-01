# RFC 0198：引用参数的自然合成委托

状态：原型。扩展 [lambda 自然类型](0195-natural-lambda-locals.md)、[静态方法组自然类型](0196-natural-method-group-locals.md)及[泛型函数实参](0197-natural-function-arguments.md)，为in／ref／out输入形成编译期合成委托类型。

## 类型来源与身份

```csharp
var advance = (ref int item) => item += 1;
var create = (out int item) => { item = 7; };
var read = (in int item) => item;
```

入口沿已有局部var直接初始化及泛型方法直接类型参数的按值实参路径。lambda须具有明确输入类型，支持普通／static、表达式体／块体、显式按值返回类型及in／ref／out混合参数；静态方法组沿已有声明签名一致性、访问和显式类型实参规则。当前自然入口仍限最多16个输入。

无默认值的纯按值输入继续复用已有Func／Action。出现in／ref／out时，按参数类型符号身份、传递方式序列及按值返回类型缓存合成委托。同一签名的lambda和静态方法组共享类型；不同输入模式、void／有值结果或不同实际类型不能混用。用户命名委托保持名义身份，不能把已合成委托值自动改成同签名用户委托或Func；直接lambda的已有目标转换保持。

合成Invoke使用固定形参名：一个参数为arg，多个参数为arg1、arg2等，不采用lambda或目标方法的局部名称。具名调用沿已有源码求值顺序与参数重排。此命名及共同类型语义用固定Roslyn C#12实际编译／执行检查。

## 泛型与表示

合成类型保存签名类型实参，泛型替换递归替换输入和结果，再按相同模式取得缓存类型，不能回退到Func或按用户泛型委托查表。类型族比较包含参数模式及void／有值结果；开放类型参数保持符号身份，具体化复用实际签名。已有自然函数类型实参推断可直接处理Keep((ref int item)=>item)或Keep(Read)。

共同lambda输入仍只准备一次，实际体沿已有目标完成；不生成候选函数副本。合成仅发生于编译期，Windows x64仍使用8字节非空Copy函数指针，复用现有间接调用ABI，不增加包装对象、捕获环境、适配器、运行时字典或新的HIR／LIR操作。

## 安全与范围边界

in继续只读冻结，ref继续独占借用，out要求完整初始化；别名、确定赋值、拥有值移动和释放规则不变。通过out产生的拥有对象仍归调用方确定性释放。按值视图输入沿已有借用规则；in／ref／out视图句柄仍未开放。捕获、未初始化读取、对in写入及重叠独占实参继续拒绝。

本轮只合成非借用按值结果的委托。ref／ref readonly或借用返回仍需用户显式声明委托及必要BorrowedFrom来源契约，不能从函数体猜测或省略来源。可选参数按 [RFC 0199](0199-natural-optional-delegates.md) 合成委托并保留默认值；params 数组见 [RFC 0257](0257-parameter-arrays.md)；参数属性、ref readonly参数及一般自然函数类型联合推断仍沿现有边界。合成类型的名称属于内部实现，不提供源码命名或稳定外部ABI。

scoped 输入按 [RFC 0258](0258-scoped-parameters.md) 保留到自然合成委托及泛型替换，缓存身份和定义匹配包含该标记；普通 out 与 scoped out 沿同一不逃逸契约。scoped 不增加函数指针的大小或运行时环境。

## 验证

固定Roslyn C#12检查共同执行值、命名及非法转换，配合HIR值、分配／释放、签名复用、指针布局、LLVM、安全负例和单次限时Release原生示例。例子见[自然引用参数委托](../../examples/natural-reference-delegates/README.md)，实际批次与失败修正记录见[进度](../进度.md)。不以此代替Rust运行性能、内存或编译速度验收。

C#10提案中合成委托的设计参考见[官方lambda改进提案](https://raw.githubusercontent.com/dotnet/csharplang/main/proposals/csharp-10.0/lambda-improvements.md)；项目共同语义仍以固定Roslyn C#12实际结果为验证依据。
