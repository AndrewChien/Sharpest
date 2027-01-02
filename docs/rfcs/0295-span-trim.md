# RFC 0295：Span 首尾裁剪与返回借用

状态：原型。补充根设计的原生文本／连续存储接口，复用[视图范围与空值](0060-empty-views-span-ranges.md)、[单元素搜索](0089-index-of.md)及[IEquatable 快照](0267-equatable-sequences.md)契约。

## 接口与重载

~~~csharp
Span<int> data = stackalloc int[] { 0, 1, 7, 0 };
Span<int> result = data.Trim(trimElement: 0); // [1, 7]，借用data
result[0] = 3;                              // 修改data[1]
ReadOnlySpan<char> text = ['\u3000', '7', '\u00A0'];
ReadOnlySpan<char> token = text.Trim();     // ['7']，不创建文本副本
~~~

Span<T>／ReadOnlySpan<T>支持Trim、TrimStart和TrimEnd。单元素形式接收T，集合形式接收同元素ReadOnlySpan，分别去除两端、起点或末端连续匹配的元素，保留中间内容。返回原存储的切片，不创建拥有集合；Span返回Span，ReadOnlySpan返回ReadOnlySpan。空来源返回空切片，全匹配返回零长度切片，无匹配保留原长度。

参数、目标类型及char特化沿固定C#接口：

| 接收者／形式 | 具名参数 | 空集合行为 |
| --- | --- | --- |
| 泛型单元素，包括Span<char> | trimElement | 不适用 |
| 泛型元素集合，包括Span<char> | trimElements | 不裁剪 |
| ReadOnlySpan<char>专用单码元 | trimChar | 不适用 |
| ReadOnlySpan<char>专用码元集合 | trimChars | 按空白裁剪 |
| Span<char>／ReadOnlySpan<char>无参数 | 无 | 按空白裁剪 |

ReadOnlySpan<char>的位置参数默认选择char特化，仍可用trimElement／trimElements选择泛型形式；因此`read.Trim(ReadOnlySpan<char>.Empty)`按空白裁剪，而`read.Trim(trimElements: ReadOnlySpan<char>.Empty)`保持原内容。Span<char>的元素／集合形式使用泛型参数名，位置空集合也保持原内容。非空char集合只裁剪明确列出的码元，不额外加入空白。

集合实参接受既有数组、可写视图、切片和有目标的集合表达式转换，条件／switch的直接集合表达式分支保留只读视图目标；不隐式拓宽整个集合的数值元素类型。无类型default／new()不隐式选择元素或集合，报告SHP3054，可使用参数名或显式类型。静态MemoryExtensions、显式方法类型实参、自定义比较器和方法组转换尚未开放；用户同名方法和无关接收者的源码扩展保持普通解析。

## 空白、相等与扫描顺序

无参数char形式及专用char空集合形式使用固定码元集合：U+0009–U+000D、U+0020、U+0085、U+00A0、U+1680、U+2000–U+200A、U+2028–U+2029、U+202F、U+205F、U+3000，共25项。NUL、U+180E、U+200B、U+FEFF及代理码元不在此集合内。不做Unicode规范化、文化转换或UTF-8解码；原生string应先显式选择AsBytes并指定字节裁剪值／集合。

元素范围沿既有默认相等：整数／char／bool、float／double，以及非借用Copy、名义实现IEquatable<T>的结构体。浮点NaN彼此相等、正负零相等。泛型须证明Copy及相等契约，unmanaged本身不赋予用户结构体按字节相等能力。

Trim先从前端扫描，遇首个不匹配后再从后端扫描，后端不越过已裁掉的前缀；TrimStart／TrimEnd只处理对应一侧。单元素形式比较来源元素快照与裁剪值；集合形式按集合顺序搜索，使用候选元素快照与来源元素快照比较，首个匹配即停止。每次用户Equals使用完整新快照，不把修改写回来源、候选或调用者裁剪值；分配和panic效果保持，零大小元素也不能跳过所需回调。比较应描述一致相等关系，不承诺.NET内部对可变Equals状态的复用行为。

## 返回来源、权限与资源

接收者和实参按源码顺序各求值一次，即使空来源也求裁剪实参。只读来源共享借用，可写来源沿普通调用的两阶段独占预留；实参可以临时只读查看来源，但不能修改／替换来源。既有可写父借用及重叠限制保持。

返回来源只包含接收者，不包含裁剪值／集合。局部创建的裁剪集合可在返回来源切片前清理；裁剪集合的生命周期不被结果延长。结果活跃期间保持对原来源的共享或独占保护，即使结果长度为0也不伪造独立静态来源。只读结果不能写入，可写结果对原存储可见；最后使用后恢复原权限。

借用返回调用要求稳定来源，沿现有局部、参数、字段或稳定借用调用规则；`MakeArray().AsSpan().Trim(0)[0]`仍报告SHP3010，应先保存拥有数组。局部拥有数组／stackalloc不能借此逃逸，辅助函数的返回来源不能被空结果或裁剪集合伪装成安全来源。

裁剪本身不分配拥有存储，不复制整个来源、不释放被跳过的元素，原拥有者仍负责完整原集合。单值／空白形式对所扫描边缘为线性时间，集合形式最多为边缘长度乘候选数；额外状态与元素快照大小成正比。用户实参工厂及Equals成本另计，panic仍致命终止，不新增异常展开。

## 实现与验证

Frontend.SpanTrim按Span具体类型、边缘方向及裁剪输入形状缓存私有函数，显式来源契约仅指向第0参数。开放模板只创建签名，具体化才请求函数体；最终体的实际返回来源继续由既有借用分析复查。

实现使用现有HIR局部值、短路循环、HirView、HirIndexOfAny及普通借用返回调用，不新增HIR／LIR指令、运行时对象或扫描器分配。前后端索引先检查区间，再读取当前元素；char空白分类只进行码元范围比较。借用分析、返回来源、所有权和LLVM均沿既有路径，不增加不成立的别名承诺。

短检查覆盖三方向／三形状、空／全匹配／中间内容、可写结果、只读／返回来源与裁剪集合清理、char重载差异、25个空白及代表性非空白、浮点、用户快照资源、泛型、参数顺序及逃逸拒绝；少量Dev／Release原生执行覆盖组合路径和忽略结果仍保留用户Equals的panic。示例见 [span-trim](../../examples/span-trim/README.md)，实际短验证与失败记录见[进度](../进度.md)。Rust仍为性能、内存及生成代码质量主对照，本功能不以零结果分配或复杂度代替性能验收，不安排长校准或全仓回归。
