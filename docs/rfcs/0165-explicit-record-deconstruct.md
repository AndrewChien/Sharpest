# RFC 0165：显式记录位置 Deconstruct

状态：原型。接续 [RFC 0164](0164-record-method-overloads.md) 的记录方法组和 [RFC 0162](0162-deconstruct-overloads.md) 的隐式选择，允许显式声明取代位置记录本来会合成的 Deconstruct。

## 声明与匹配

```csharp
readonly record struct Point(int X, int Y)
{
    public void Deconstruct(out int first, out int second)
    {
        first = X + 2;
        second = Y + 2;
    }
}

Point point = new(1, 2);
var (a, b) = point; // 3, 4
```

对当前支持的非空 readonly record struct，若原始声明中存在名为 Deconstruct 的非泛型方法，其显式形参数量、类型顺序和引用参数形状与全部位置属性匹配，则它是完整位置声明。要求 public、实例、按值返回 void，且全部参数均为 out；不符合时报 SHP3028，不能回退到自动合成。重复源码签名仍由原方法组报 SHP1003。

参数名称可以与位置属性不同，方法体不必原样复制属性。它与其他方法一样检查确定赋值、只读接收者、拥有移动、借用来源及全部正常返回路径的 out 初始化。NoInlining 等既有声明契约保持。

匹配并检查成功后，不再为该原始记录及其构造实例添加第二个位置 Deconstruct。其他合成相等／哈希、位置构造、属性与 Copy with 规则保持；不自动在用户方法前后添加属性读出、克隆或包装函数。

该规则与 C# 记录结构提案的[位置成员与解构约定](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/proposals/csharp-10.0/record-structs#positional-record-struct-members)对应；共同范围另由本机实际 C# 编译与执行核对。Sharpest 的所有权差异仍以项目契约为准。

## 泛型原始声明

判断是否取代合成入口时只比较定义上的原始类型，不把具体化后偶然相同的签名当成替换：

```csharp
readonly record struct Pair<T>(T Value, int Tag) where T : unmanaged
{
    public void Deconstruct(out T value, out int tag)
    {
        value = Value;
        tag = Tag + 4;
    }
}
```

该声明取代所有 Pair<T> 的位置合成入口，包括后续函数体绑定期间才首次出现的具体类型。开放体仍独立检查，不以 int 实例绕过未证明的 Copy／默认值／来源要求。

若上述用户声明改成 out int／out int，原始签名与 out T／out int 不同，就继续保留合成入口。Pair<int> 上的签名重合按 RFC 0164 的原始具体程度选择；不能为了省略重复函数而改变这种声明关系。匹配状态按原始记录类型身份保存，不按替换后的参数类型或全局方法名保存。

## 调用、输出名称与所有权

显式调用、声明／赋值／混合解构、foreach、is／switch 位置模式都沿已有解构路径调用该用户方法。命名位置使用选中方法的输出参数名；经过接口约束调用时保留所选接口的参数名和签名，仍不依赖实现声明顺序。

拥有记录可以提供完整位置声明，但方法必须实际交出合法的拥有输出。例如通过显式 new 或字符串插值构造独立输出，不能从只读位置属性隐式复制或移动原拥有值。没有用户声明时，仍不为拥有记录合成复制拥有属性的 Deconstruct。

普通声明／赋值解构沿用 struct 值快照：Copy 接收者复制，拥有接收者移动。位置查询保留原拥有来源，新建的 out 资源由查询暂存清理。foreach 继续遵守 RFC 0129；需要拥有 struct 快照时使用显式 IntoIter，不能从普通遍历的只读元素移出。丢弃输出、正常退出及 break／continue／return 的清理由现有解构与作用域路径完成。

## 表示与边界

前端只记录原始记录是否有合法完整位置声明，并据此抑制合成。执行复用原始用户 FunctionSymbol、HirDeconstruction／HirCall 和直接 LirCall，没有新增目标运行时状态、重载表、委托、转发函数或解构堆对象。

允许其他数量、类型、按值参数或泛型 Deconstruct 重载共存；它们不会仅因同名而取代合成。隐式调用沿 RFC 0162 选择，不从左侧目标类型或位置子模式反推。拥有输出仍不能是借用值。精确替换记录 Equals／GetHashCode、可写记录、record class 和记录显式构造仍未开放。

可运行代码见[显式记录解构示例](../../examples/record-deconstruct/README.md)。RecordDeconstructTests 覆盖本机 C# 共同结果、HIR 资源计数、LLVM、少量 Dev／Release 原生执行、错误声明及所有权拒绝，并检查没有多余合成入口、属性保持及泛型偶然重合。C# 的 IntoIter 适配器只比较值；具体失败修正和短批次见[进度](../进度.md)，不替代 Rust 性能、内存或编译速度验收。
