# RFC 0089：单值视图 IndexOf

状态：原型。关联 RFC 0067、0077；推进连续存储与文本解析所需的标量搜索原语。

## 接口与语义

支持 `Span<T>.IndexOf(value)` 和 `ReadOnlySpan<T>.IndexOf(value)`，T 支持现有整数、bool 和 float／double；浮点默认值相等及有界向量见 [RFC 0247](0247-floating-collections.md)。返回视图内等于 value 的最小下标；空视图和未匹配返回 `-1`。char 按完整 UTF-16 码元比较，包括 NUL、未配对代理项及所有16位值，不转码或规范化。bool 使用既有规范0／1存储。

沿用 C# 实例扩展调用语法，支持按值位置参数或 `value:`。先求值接收者，再求值 value，各一次；即使来源为空也必须求值 value。用户 IEquatable<T> 元素另见 [RFC 0267](0267-equatable-sequences.md)。连续子序列重载及无类型default／new()的消歧规则另见 [RFC 0293](0293-span-sequence-search.md)。不支持零值／多值 IndexOf、自定义比较器、静态 MemoryExtensions 调用和显式方法泛型实参。内建调用形状或元素不支持时报告 `SHP3045`，参数类型不匹配沿用类型诊断；用户类型的同名实例方法继续普通绑定。RFC 0077 的 `IndexOfAny(value0,value1)` 保持，`IndexOfAny(value)` 仍未开放。

## 借用与中间表示

只读借用来源，不消费、保存、修改或复制来源，不分配拥有存储。来源及所有候选来源在 value 求值完成和搜索结束前受保护，禁止实参表达式修改、移动、释放或替换来源。返回 int 不延长借用，最后使用后恢复既有权限；临时拥有者、返回／条件视图、ref struct 字段、List 有效前缀和 stackalloc 沿用已有规则。

HIR 复用 `HirIndexOfAny`，Second 为空明确表示单值搜索，First 只有一个表达式。Lowering 先建立来源借用，再将 First 求值一次；LIR 复用既有 `LirIndexOfAny`，两个 Operand 指向同一已求值值。后续所有权、确定赋值、范围分析和原生后端沿用原检查。借用返回遍历仅访问实际存在的表达式；解释器也复用已求值的标量，不重新运行 First。

## 原生实现与边界

复用 RFC 0077 的有界128位内核，整块可读时才加载，align 1，无匹配尾部逐元素扫描；空来源不解引用。每块处理16个 byte／bool、8个 char 或4个 int。只有掩码非零时才计数尾零；char 的字节掩码按每码元两位还原下标。相同 Operand 使 O2 可以消除重复相等测试；实际生成代码仍须检查，不能把这个机会直接当作性能证明。

不扩大 C ABI 可导出的元素范围，不添加 noalias 或新的 CPU 特性要求。未调用搜索的模块不生成搜索 helper。单值 API 不新增独立的运行时存储或分配器。

## 验证

C#／HIR／native O0/O2 比较四种元素、完整高位、首匹配、缺失、空来源、切片、具名参数、求值顺序、来源权限和资源轨迹。byte／char 原生 DLL 覆盖保护页两端、只读页、所有码元、向量边界及首匹配掩码。int／bool 通过解释器与 native 可执行程序验证，不借本功能扩大外部 ABI。

Rust 是生成代码的主对照，保留常规 iterator 和有界 SSE2 实现的实际 IR、机器码、目标及工具链版本。代码相似、函数更小或零新增分配不能代替完整性能与进程内存验收。复现入口见 [单值搜索探针](../../benchmarks/index-of/README.md)，逐轮结果统一写入 docs 专题。
