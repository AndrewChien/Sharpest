# RFC 0308：接口约束的同步枚举

状态：已实现源码接口约束下的同步枚举，引用Current扩展见[RFC 0309](0309-reference-current-foreach.md)。扩展[RFC 0307](0307-pattern-foreach.md)，对应根设计第7.3节的静态泛型接口及第8.3节的静态枚举器；接口值／动态枚举不在本RFC范围。

## 泛型入口与类型

foreach来源可为具有相关接口约束的类型参数，GetEnumerator返回的枚举器也可为类型参数。例如：

~~~csharp
interface ISource<E> { E GetEnumerator(); }
interface ICursor { bool MoveNext(); int Current { get; } }

static int Sum<S,E>(ref S source)
    where S : ISource<E>
    where E : ICursor
{
    int sum = 0;
    foreach (var value in source) sum += value;
    return sum;
}
~~~

类型参数只获得约束声明的成员，不以未来具体类型恰有同名方法为依据。ISource／ICursor是示意名称，不新增编译器内建接口或标准库协议；用户可使用满足同样形状的已有名义接口。来源和枚举器可分别使用约束或命名具体类型，支持泛型拥有者、接口泛型参数、接口继承和既有无捕获泛型局部函数。

GetEnumerator／MoveNext仍须为无显式参数的非泛型实例方法；MoveNext按值返回bool，Current为可读实例属性，按值形式沿原契约，引用形式见[RFC 0309](0309-reference-current-foreach.md)。带参数或泛型方法不充当本阶段的无参数模式。同一接口内按既有方法组过滤无参数形状；无关接口提供同名成员仍沿现有SHP3042歧义规则，不能凭具体类型的单一实现消歧。

接口约束的Current<T>可以返回调用者的泛型元素类型。Copy自动属性按现有接口字段映射直接读取；拥有结果须来自合法getter，不能将拥有自动属性投影转成移动。普通变量与元组／Deconstruct循环头继续沿RFC0307绑定，独立拥有结果可移动到循环变量、经函数返回交给调用方；所有权检查不因泛型而省略。

## 模板选择和具体化

前端按原始foreach节点和GetEnumerator／MoveNext／Current角色分别保存选中的接口声明以及词法类型实参上下文。三个隐式成员不共用单一语法键，也不覆盖来源表达式本身的普通约束调用、Current读取内部的调用或循环头解构选择。

开放模板检查确定的成员效果。具体化后依据保存契约替换完整签名，再查找对应public实现；Current可映射到匹配的Copy自动属性，否则选择getter。来源函数、枚举器和元素的类型参数分别替换，沿用方法／拥有者／外层局部函数的独立上下文槽，允许方法参数名称遮蔽拥有者或外层参数名称。

实际HIR及原生代码直接调用具体实现，或直接读取已映射字段，不保留接口值、装箱、运行时泛型字典或动态分派表。未调用的开放函数也须通过约束形状、只读权限、确定赋值、借用和所有权检查；不能靠只执行合法具体实例绕过模板错误。

## 接收者、所有权与清理

来源求值一次，GetEnumerator调用一次，返回枚举器保存为一个可写局部；MoveNext及Current共享同一存储。来源稳定位置按既有接收者模式调用，临时来源和每轮绑定遵守RFC0307的范围。接口默认可写接收者不接受in／ref readonly来源，除非GetEnumerator契约使用已有ReadOnlyReceiver；具体实现须满足接口接收者效果。

全Copy数据模型无需因约束遍历增加堆存储。拥有枚举器／元素沿普通具体化清理，正常耗尽、continue、break和return均清理尚有的资源；返回的拥有结果转交调用方，不随枚举器再释放。实际class枚举器实现原生IDisposable时，统一drop调用一次钩子再清理字段，无须让枚举算法把该具体实现细节写入另一套释放协议。

引用Current已按[RFC 0309](0309-reference-current-foreach.md)接通；扩展入口已按[RFC 0310](0310-extension-pattern-foreach.md)接通；借用聚合枚举器按[RFC 0311](0311-borrowed-pattern-foreach.md)接通，接口入口须声明借用返回来源；异步、接口值／动态IEnumerable和struct释放钩子继续按原边界拒绝。List构造、AddRange和集合表达式的来源范围没有随本功能扩大；实际语言兼容性不能由接口名称推导。

## 验证范围

必要短验证覆盖单侧／双侧约束、同名重载、继承菱形、多个具体化、来源本身的约束调用、只读接收者、可变Current、泛型Current及自动字段映射、泛型拥有者／局部函数的名称遮蔽、解构、独立拥有返回和资源清理。非法约束、歧义、ref结果及非法移动通过未调用模板验证。一个release原生程序同时执行受约束Copy struct与拥有class枚举；相关旧模式和接口属性只做定向回归。

C#共同执行仅验证重叠值语义，Sharpest释放顺序另由资源模型和原生输出检查。未运行全仓、旧原生矩阵、历史回放或长性能校准，不从直接调用或解释器零分配推导Rust性能／内存／编译速度目标达标。实际批次与失败修正写入[进度](../进度.md)，用法见[constrained-pattern-foreach示例](../../examples/constrained-pattern-foreach/README.md)。
