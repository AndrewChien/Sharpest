# RFC 0010：字段赋值的精细地址保留

日期：2026-12-24  
状态：当前 class/struct 字段赋值子集已实现；后续 RFC 0011 接通拥有字段赋值表达式。借用局部/返回、用户析构、失败展开和完整健全性评审仍待完成。  
依赖：RFC 0003–0009；根设计第 5、6、11、17 节。

## 源码行为与求值顺序

赋值按左侧位置、右侧值、安装新值的顺序执行。右侧求值完成后，清理目标当时仍拥有的旧值，再写入右侧结果。右侧可以移动、替换目标本身，也可以操作同一根位置的兄弟字段；不能使左侧已经选择的存储地址失效。

```csharp
pair.Left=pair.Right;           // 移动 Right，释放 Left 旧值，再安装
box.Child=box.Child;            // 移出再放回同一对象，不提前释放它
box.Tag=(box.Child.Value=7);    // 先完成内层写入，再安装外层标量值
box.Child=Swap(ref box.Child);  // RHS 可先替换 Child；外层再清理 RHS 留下的当前值
```

非 Copy 字段继续按移动语义解释。第一行之后 Right 无效，仍读取 Right 或整体消费未恢复的 pair 会报 OWN2001；不会为兼容 C# 引用赋值而引入隐式共享。普通 in/ref 值借用的冻结和独占规则保持原义。

## 地址依赖

编译器只保留到达赋值目标途中必须解引用的 class 句柄。它们是目标路径的严格祖先；目标自己的 class 句柄不属于依赖，因为写入该句柄槽位无需解引用它。

| 目标位置 | 必须保持有效的 class 句柄 | RHS 可执行的操作示例 |
| --- | --- | --- |
| box.Child | box | 移动/替换 Child，修改其他 payload 字段 |
| box.Child.Value | box、box.Child | 修改 Child.Value 或兄弟 payload；不能替换 Child |
| holder.Value.Left.Tag（Value/Left 为内嵌 struct） | holder | 可以替换 Value 或 Left，位置仍是同一 payload 中的字节 |
| local.Child（local 为内嵌 struct） | 无 | 可移动或替换整个 local，再向原槽位的 Child 字段写入 |

修改一个句柄的祖先位置也会使它失效，因此整个根的移动/消费/覆盖及包含受保护句柄的聚合替换均拒绝。对任意保护路径 H，写入或移动路径 W 在 W 包含 H 时冲突；仅修改 H 的 payload 后代不改变 H 的指针。

```csharp
box.Child.Value=Consume(box.Child); // OWN2002：移走地址依赖的 Child 句柄
box.Tag=Consume(box);               // OWN2002：移走 box 句柄
holder.Value.Left.Child.Value=Replace(ref holder.Value); // OWN2002：覆盖所经 Leaf 句柄
```

内嵌 struct 的槽位寿命不等于其中拥有值的有效期。`owner.Tag=Consume(owner)` 可以执行：原有值被消费，Tag 字段在仍存在的局部存储中重新初始化；其余字段仍处于已移动状态，不能据此整体读取 owner。相反，`owner.Child.Value=Consume(owner)` 需要 Child 句柄存活，必须拒绝。

左侧的所有祖先 class 句柄在求 RHS 前就须有效。即便 RHS 打算重新填充它，也不能用未初始化或已移出的 class 句柄先形成目标地址。允许直接填充空 Child 字段，不允许通过空 Child 写其 payload。局部 struct 的逐字段初始化继续有效。

当前赋值目标只支持变量及其字段链；没有索引、属性或临时接收者写入。未来加入这些位置时，须显式保存有副作用的寻址操作，不能依赖本子集中字段链没有额外求值副作用的事实。

## IR 与检查

LirBorrowStart 的 AddressOnly 保留现在指向完整赋值目标路径，取代 RFC 0008 的整个 root 共享保留。确定赋值只检查严格祖先 class 句柄，目标本身可以尚未初始化。RHS 后结束地址保留，再由 LirStore 检查真实写入与其他值借用的冲突。

Ownership IR 的 AddressOnly Borrow 不提供值访问能力，仅保护声明路径的严格祖先句柄。它必须是没有激活阶段的共享保留；ReadLoan、WriteLoan 或两阶段激活不能把它当作值借用使用，无效 IR 报 OWN0001。普通 Borrow 和 RFC 0009 的 ref 阶段规则不变。路径描述来自 SourceOwnership 的有限类型/实际路径形状。

地址保留参与既有最后使用分析、分支合并和循环不动点。任何执行到其 EndLoan 的路径，都不能在期间修改受保护句柄。普通 in 冻结完整子树，普通 ref 保留阻止重叠写入；地址保留不会放宽它们的值契约。

LLVM 不为地址保留增加指令。后端仍在安装时物化目标地址；祖先句柄受保护、内嵌槽位未结束寿命，因此它仍指向左侧先前选择的位置。移动过的目标字段是空值，重复清理安全；右侧替换留下的新目标则必须在最终覆盖时清理。

HIR 在求 RHS 前取得 RuntimePlace，增减操作也只取得一次位置；随后读取目标的当前旧值并安装结果。其对象/聚合更新、资源身份和释放记录独立于 LIR。原有单资源 ResourceTrace 仍拒绝字段图与 AddressOnly 保留，字段行为由 HIR/native 对照核实。

## 验证与 Rust 主对照

FieldAssignmentCases 的 34 个程序共同进入实际 C# 输出、HIR 资源和 native O0/O2 四条路径，覆盖 class/struct 自赋值、兄弟转移、右侧消费/重借用、整个内嵌值移出/替换、混合字段、嵌套标量赋值、条件/循环、部分恢复及只读/独占上下文。另有 17 个源码负例、4 项手写事件顺序、分配消除和实际基准小输入资源检查。

AddressReservationTests 的 23 项直接 IR 检查覆盖严格祖先有效性、兄弟移动、目标空洞、目标重借用、祖先移动/覆盖、只读冻结、无效 IR、分支、循环及内嵌槽位恢复。测试不能替代完整借用健全性评审。

新增 transfer_owned / Rust Box 对照：先借用两个 Leaf 做深度 5 递归，直接把 Right 移入 Left，再对保留的同一个 Leaf 做第二次递归读取。双方正常优化，每轮保留两次 4 B 分配，在两次调用之间释放旧 Left；均消除聚合存储及动态清理状态。四轮 seed=7 的独立输出为 27707，HIR/native 观察版为八次分配/释放、累计 payload 32 B、峰值二对象/8 B。

本轮单进程 smoke 耗时比 1.0235 不作完整达标结论。全部六项原始结果、54 项指纹、实际 DLL 反汇编、布局与独立重算保存的输出见 `benchmarks/codegen/2026-12-24-field-assignments.md`。后续 RFC 0011 已接通拥有字段赋值表达式；借用来源/返回、无法消除的真实寿命与独立内存实验继续推进。
