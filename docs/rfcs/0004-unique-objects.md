# RFC 0004：唯一 class 的源码所有权与原生执行

状态：实验；本 RFC 为仅含 Copy 字段的初始子集，RFC 0006 扩展 class 拥有字段  
日期：2026-12-23  
关联：RFC 0001、0003；根设计第 6、11、13、17、20 节

## 本次范围

允许仅含可 Copy、可默认初始化字段的非静态 class：无参 new、上下文 new()、字段初始值、嵌套 Copy struct、字段读写、唯一拥有位置间移动、按值参数消费、对象返回及正常退出清理。class 句柄为 8 字节，payload 独立分配，按声明顺序与目标对齐布局，不含 CLR 对象头或隐式引用计数。

后续 RFC 0006 已接通 class 直接拥有 class 字段的构造、替换与递归清理；RFC 0007 接通拥有型 struct 的完整构造、整体移动和混合内嵌字段执行。RFC 0005 已接通 in/ref 函数借用；本 RFC 初始阶段尚无此能力。尚无用户构造函数、析构、Dispose 钩子、借用返回、可空 class、数组、共享拥有者或线程模型。default(class) 不是合法值。当前仅 Windows x64。

## 移动与求值

Copy 值保持现有按值语义。读取 class 变量作为拥有值会移动，源位置失效；字段接收者的访问借用其根对象，不移动根拥有者。按值传参转交清理责任，返回值转交给调用者。

例如 Node second=first 会移动 first；之后读取 first 是 OWN2001。second=Pass(second) 先消费参数，再接收返回对象。读取 second.Value 只读取字段。

赋值先计算右侧，再释放目标旧对象并安装新对象。x=x 与 x=Pass(x) 可用。赋值表达式返回目标位置：如果该结果接着被用于另一个拥有上下文，目标又被移动。因此 a=b=new Node() 最终只有 a 拥有新对象；之后读取 b 会拒绝。这是现有 C# 语法下明确声明的语义差异。

函数实参从左到右求值，拥有实参立即移动到独立临时位置，再求值下一实参。Both(a=Make(11), a=Make(13)) 的第一个参数不能被第二个赋值改写。返回拥有值在任何局部存储结束前另行移动快照，清理其余值后转交调用者。(a=Make()).Value 作为字段接收者保留 a 的拥有权；用于 Take(a=Make()) 则消费该位置。

字段赋值在右侧求值期间建立根对象的共享保留借用，写入前结束该借用。允许 n.Value=n.Value+1；拒绝 n.Value=Take(n) 或 n.Value=(n=Make()).Value，避免保存的字段位置对应已释放对象。当前保守到整个对象，右侧修改同一对象的其他字段也可能拒绝；没有宣称字段互不相交的借用能力。

## CFG 与静态检查

LIR 明确区分 LirAllocate、LirMove、LirDrop 和赋值保留的 LirBorrowStart/End；拥有值不可使用 LirCopy。源码局部与参数继续沿用 RFC 0003 的 StorageLive/StorageDead。

SourceOwnership 将拥有槽位映射到已有 Ownership IR。分配产生有效拥有者；移动使源失效；字段读写检查根拥有者；调用与返回消费拥有者；StorageDead/临时清理使用条件 drop。入口参数的抽象 Allocate 只描述传入值有效，不代表运行时重新分配。源码诊断保留块/指令对应位置，覆盖分支汇合和循环不动点。

Ownership IR 新增三种操作：DropOwner 释放实际仍存在的值；ResetOwner 用于新的存储生命周期且拒绝仍可能拥有资源的状态（OWN2005）；ConsumeOwner 把对象移交当前函数之外。独立资源轨迹分别记录本地释放与转出。class 字段的确定初始化义务是根对象已经构造；不能靠 Node n; n.Value=1 写入一个并不存在的 payload。

## 清理边界与原生运行

源码变量在正常离块、return、break、continue 处，按 RFC 0003 的声明逆序结束；若仍拥有值则释放，已移动/未初始化位置不释放。for 头部拥有变量保留至循环退出。

每个声明初始化、表达式语句、return、条件和循环增量表达式建立完整表达式清理边界。该表达式产生的拥有临时位置在边界处按槽位创建逆序条件清理，转出的返回值除外。拥有临时槽位在函数入口统一置 null，保证条件表达式未选择的分支也可安全参与条件清理；它们不采用只在分支内部开始、汇合后读取的存储生命周期。

原生运行库仅在函数含拥有槽位时引入：GetProcessHeap、HeapAlloc（HEAP_ZERO_MEMORY=8）和 HeapFree。分配 payload，句柄与移动临时不额外分配。移动先读取并清空源，再释放目标旧值并安装新值。null 是内部“该槽位当前不拥有对象”的标记，不是可被源码读取的 class 值。所有清理先于对应 lifetime.end。

实际必要分配失败时 ExitProcess(70)。panic 仍为终止进程，不承诺栈展开、资源回调或失败路径轨迹。参考执行器异常路径上的宿主 finally 不构成原生清理保证。

## 分配消除的契约

源码 new 表示逻辑对象，不保证发生一次可观察的系统堆分配。实现可消除不逃逸、结果不需要物理对象的分配及对应释放；OOM 只针对实际保留的必要分配。未来有可观察构造/析构或分配器 API 时，须重新验证相应边界，不能借分配消除省略用户副作用。

当前 allocator wrapper 使用 noalias、allocsize(0)、allockind("alloc,zeroed") 和 alloc-family="sharpest_alloc"；释放 wrapper 返回 void、参数使用 allocptr、allockind("free") 且 family 相同。仅描述实际提供的分配/零初始化/释放行为；未附加宽泛 memory(none) 等假设。两个 wrapper 保留 noinline，使 LLVM O2 能在 helper 被内联到 Windows API 调用之前识别配对。此处不是对原始返回 i32 的 HeapFree 错误标注 void 释放契约。

首个候选只有分配属性，仍过早内联，没有消除堆调用；加入 noinline 后，同一拥有循环可消除分配、字段存储与释放。额外 memory 属性的试验未采用。失败批次和候选保留，不能仅凭一个候选的计时宣称完整内存/性能验收。

## 独立验证及证据解释

HIR 参考执行器独立管理对象身份、有效状态、字段数组、实际声明作用域和每层完整表达式的临时根。正常运行记录分配数、释放数、峰值活跃对象和事件；它不复用 LIR 的清理指令。

OwnerCases 覆盖构造/初始化顺序、字段更新、Copy payload 独立性、移动/覆盖/自赋值、参数快照、递归返回、条件临时、未用返回值、循环重初始化、break/continue、头部拥有者和空对象。共同结果分别与实际 C#、HIR、原生 dev/release 比较；C# 对照仅证明共同输出，不验证 Sharpest 的移动拒绝规则或确定性释放。

原生资源测试在测试 IR 的实际分配/释放之后插入观察回调，核对指针身份、HeapFree 成功、重复释放、遗漏释放、释放顺序和峰值活跃对象。带观察回调的 allocator 不再满足可消除的分配器契约，测试必须移除 allockind/family/allocptr 声明，再生成测试产物；正式 emitter 不包含计数器或观察回调。该测试验证实际保留的清理路径，不宣称正式优化产物仍执行相同次数的分配。另用正式未仪器化产物验证 dev/release 输出，以及 O2 对不逃逸对象的分配消除。

Rust 从开始即作为对象布局、优化后 IR、实际 DLL 反汇编与计时的主对照，入口为 eng/owned-objects.ps1。该入口当前只有单进程 timing smoke，记录失败批次且双方均允许优化掉不必要分配。分配全部消除的案例不能充当真实分配吞吐、堆高水位或 RSS 的内存验收；仍须建设无法消除的短/长命负载与共享图。

实现参考：LLVM 20.1 LangRef 的 allocator family、allockind、allocsize 和 allocptr 约束；访问日期 2026-12-23。

- https://releases.llvm.org/20.1.0/docs/LangRef.html#function-attributes
- https://releases.llvm.org/20.1.0/docs/LangRef.html#parameter-attributes
