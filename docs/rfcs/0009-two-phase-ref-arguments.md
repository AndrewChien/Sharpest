# RFC 0009：ref 实参的两阶段借用

日期：2026-12-24  
状态：当前同步函数调用子集已实现；后续 RFC 0010 接通字段赋值精细地址保留。借用局部/返回、out/scoped、异常展开和完整健全性评审仍待完成。  
依赖：RFC 0003–0008；根设计第 5、6、11、17 节。

## 源码行为

ref 实参从左到右先保留其位置；其他实参求值完成后，再激活所有 ref 的独占借用，进入同步调用。此时才开始独占访问，被借用位置须在保留时已经完整初始化。保留不是可供用户读取或写入的引用值。

```csharp
Replace(ref n,n.Value+1);
Replace(ref n,Read(in n)+1);
Set(ref point.X,point.X+point.Y);
```

以上写法现在允许。第二个实参中的普通读取产生按值快照；内层 in 调用先完成并结束借用，再进入外层独占调用。class、拥有型 struct、Copy struct、标量及其字段位置适用相同阶段规则。ref 参数自身的重借用与循环调用也适用。

求其他实参期间，保留的路径按共享访问保护：允许读取，禁止重叠写入、移动、消费、释放与替换。父路径的修改会使子位置失效，因此也禁止；不相交兄弟字段可以更新或移动。临时接收者只求值一次，临时拥有值继续遵守完整表达式结束时清理的既定规则。

```csharp
Set(ref x,x=3);              // OWN2002：保留期间写入
Replace(ref n,Consume(n));   // OWN2002：保留期间移走拥有值
Two(ref x,ref x);            // OWN2002：激活时两个位置重叠
Overlap(ref x,in x);         // OWN2002：同一调用中仍活跃的共享借用
```

激活独占借用时排除自身，检查其余仍活跃的共享借用、独占借用和保留。两个 ref 的位置必须不相交；父子 ref 或与同一次调用的重叠 in 参数仍拒绝。in 在调用期间仍冻结位置和负载，ref 在每条正常返回路径仍须恢复完整值。

本 RFC 只扩展 ref 实参，没有放宽当时字段赋值 RHS 的根保留。后续 RFC 0010 已独立放开 `pair.Left=pair.Right` 等安全字段赋值；拥有字段赋值作为拥有值表达式、ref 局部或 ref 返回仍未实现。

## 所有权 IR 与控制流

Borrow 增加 TwoPhase 标志，默认关闭，旧的独占 Borrow 仍立即生效。只有独占 Borrow 可以分阶段。ActivateLoan 是显式阶段边界，不代表运行时操作；ReadLoan/WriteLoan 要求借用在所有路径已经激活，EndLoan 可以结束保留或已激活的借用。

每个借用的数据流状态为 Absent、Reserved、Active 的可能集合。分支合并取并集，检查使用时要求必要阶段在所有路径成立；例如 Reserved|Active 不能被视为已经激活，Absent|Reserved 不能激活。任何路径可能 Active 的独占借用都会阻止重叠的直接读取。新状态参与循环不动点；激活必须只有一次，循环中须重新保留再激活。

ActivateLoan 作为借用使用点加入最后使用分析，使保留一直保护到激活。取消、重复激活、结束后激活、只在某分支保留、只在某分支激活和跨回边重复激活都有直接 IR 测试。未建立/已结束沿用 OWN2004；非法阶段使用或重复激活使用 OWN2007；共享分阶段、激活普通借用或未知借用属于 OWN0001 无效 IR。

## LIR、寻址与原生表示

LirBorrowStart 在 ref 实参位置产生 TwoPhase 保留；全部实参求值之后、LirCall 之前插入 LirBorrowActivate；调用后逆序结束。确定初始化检查仍发生在 BorrowStart，激活没有值输入或目标。字段路径及祖先句柄均由保留保护。

LLVM 发射忽略阶段标记。当前发射器在 LirCall 才物化引用地址；保留禁止期间修改地址依赖的祖先句柄，临时接收者已在实参求值时保存在槽位，因此延迟物化不改变所指位置。后续若允许索引、属性、可变容器或地址逃逸，必须重新验证这项前提。

没有新增运行时阶段变量、锁、引用计数或检查分支；ref 的 noalias nocapture、in 的 nocapture readonly 契约保持原义。独占仅覆盖被调函数运行期间；实参求值期间的只读快照发生在这之前。普通 in 不会因此获得 noalias。

HIR 继续按源码顺序获取 RuntimePlace 与按值实参，不重放 LIR 检查标记。单资源 Ownership IR 的 ResourceTrace 识别激活并核对资源存活；它仍不解释字段图。字段图资源事件由独立 HIR 和 native 回调比较。

## 验证与 Rust 主对照

TwoPhaseBorrowCases 的 29 个程序覆盖标量、Copy/拥有型 struct、class、混合字段、嵌套 in、条件/短路、循环、重借用、递归、兄弟写入/移动与临时位置求值。共同进入 C# 输出、HIR 资源及 native O0/O2 四条路径，另有 18 个调用冲突负例、未完整初始化检查和手写释放顺序。TwoPhaseOwnershipTests 的 35 项检查覆盖线性阶段、最后使用、分支合并和循环回边。

新增 two-phase-borrows 原生示例。Rust 代码生成主对照见 `benchmarks/two-phase-borrows`：标量、Copy struct 和唯一 Node 三个循环；Rust 先求只读快照，再建立 &mut，保持任务和求值语义一致。双方允许内联及分配消除，没有单边 black_box 或强制分配。

额外构建 Sharpest 显式局部快照版本，只用于定位两阶段语法成本；Rust 仍是主对照。实际 DLL、优化 IR、反汇编、315 个逐项输出、源码/产物指纹及独立核验保存在新结果目录。细节和证据边界见 `benchmarks/codegen/2026-12-24-two-phase-borrows.md`；没有本轮计时、进程内存或完整语言性能结论。
