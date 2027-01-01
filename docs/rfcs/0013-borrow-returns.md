# RFC 0013：单一输入、固定路径的借用返回

日期：2026-12-24  
状态：本 RFC 的单一来源子集已实现，RFC 0037 已扩展当前源码内的多候选分支返回调用及条件 ref 表达式；跨包契约及完整健全性评审仍待完成。
依赖：RFC 0005、0008–0012；根设计第 6.2、6.5 节。

## 语法与契约

沿用 C# 的 `ref T` / `ref readonly T` 方法返回类型、`return ref place` 和 `=> ref place`。本 RFC 规定最初的单一输入、固定来源子集；RFC 0037 已接通多个借用输入或固定字段候选的分支返回调用、条件 ref 表达式、完整候选 loan 与父借用链。下文描述原始子集，多候选边界以 RFC 0037 为准；动态集合元素引用返回见 [RFC 0167](0167-element-reference-returns.md)。

```csharp
static ref Node Child(ref Owner owner) => ref owner.Child;
static ref Node Forward(ref Owner owner) => ref Child(ref owner);
static ref readonly Node Frozen(in Node node) => ref node;

Owner owner=MakeOwner(1);
ref Node child=ref Forward(ref owner);
owner.Tag=8;                          // 与返回的 Child 路径不相交
child=MakeNode(7);                    // 释放旧 Child，并替换原字段
ref readonly Node frozen=ref Frozen(in child);
return frozen.Value;
```

返回类型的 readonly 限制覆盖被借子树；不能通过字段、递增、再借用为 ref 或可写返回绕过。Copy 结果的普通读取产生快照；非 Copy 结果的按值读取仍移出源位置。丢弃借用返回调用只执行调用，不移出或释放所指拥有值。

调用结果可作为 ref 局部初始化、字段接收者、赋值/增减目标、另一个 in/ref 实参或借用返回来源。复合赋值先求一次目标位置、读取旧值，再求 RHS 并写回；具有副作用的返回调用不会被重复执行。

## 来源推断与逃逸

前端之后、LIR 降低之前，逐方法推断 `(ParameterIndex, Fields)` 契约。来源经过局部别名和其他已推断调用替换；每个正常返回语句都必须指向同一输入的同一固定路径。分支仅决定执行流程、不改变返回位置时可接受。

递归和互递归使用固定点推断。至少需要一个可解析的返回来源锚点，再将契约传播到递归调用；最后重新检查所有返回语句。不从只有循环依赖、没有锚点的调用图猜测来源。

以下情况在发射 LLVM 前拒绝：

- 返回局部值、局部对象字段、按值参数拥有的存储或它们的局部别名。
- 借用返回调用的来源实参依赖临时值，即使本次调用立即取值也保守拒绝。
- ref 重新绑定以及无锚点递归。不同返回来源/固定字段、条件 ref 位置及额外 in/ref/视图输入现由 RFC 0037 扩展；下文的单一来源描述仅代表本 RFC 原始阶段。
- 可写返回引用来自 in 参数或 readonly 返回位置。
- ref 输入的拥有值在正常退出时仍处于整体或部分移动状态。

类型/语法错误沿用现有诊断；非法返回位置使用 SHP3009，无法证明来源或临时逃逸使用 SHP3010，不同固定路径使用 SHP3011。此阶段允许有来源锚点的递归，不承诺递归一定终止。

推断只处理当前编译输入。没有冻结 `[BorrowedFrom]` 拼写、跨包签名编码或借用字段存储协议；公有方法当前可在同次编译中调用，借用返回本身不开放给现有仅 int/void 的 C 导出 ABI。

scoped 参数按 [RFC 0258](0258-scoped-parameters.md) 排除返回来源，并在每条返回上检查不可逃逸；不限制合法 Copy 值或独立拥有值的返回。局部 scoped 按 [RFC 0259](0259-scoped-locals.md) 在展开别名前排除返回来源，字段／元素、分支、转发与聚合构造继续保留限制。

## 真实地址与规范来源

LIR 将两件事分别保存：`Place.Root/Fields/ThroughLoan` 表示所有权分析使用的规范来源；`ReferenceValue` 和 `Place.AddressReference/ReferenceDepth` 表示实际调用返回的指针及它已经覆盖的字段前缀。后续加载、存储和子字段寻址使用真实返回指针，不根据推断契约省略调用或重新猜测地址。

实参仍按 RFC 0009 的两阶段规则求值、激活和调用。调用结束后关闭实参 loan，再从原实参的来源权限建立结果 loan，将返回的固定字段契约替换到调用方位置。结果只保护返回路径及使地址有效所需的祖先；不把整根实参的独占权限无故保留到结果最后使用。通过旧别名创建新结果时，保留父来源链，结果的使用使祖先 loan 同时活跃。

引用返回终结器检查位置权限和有效状态，不消费拥有值。借用参数的 StorageDead 只执行 CheckInitialized，以验证正常退出时恢复完整；它不读取、释放或结束调用者存储。确定赋值同样保留借用参数的事实，直到终结器完成返回位置检查。非借用局部的存储结束规则不变。

LLVM 函数和调用使用 `ptr` 返回；只对实际返回来源参数撤销 nocapture，不给返回指针添加 noalias。合法的 readonly 和 ref 输入的既有互斥契约继续保留。IR 属性按 LLVM 20.1 语义复核，当前未采用更精细的 `captures(ret: ...)` 属性。

普通 `in class` 仍直接传 payload。若契约返回这个 class 的根句柄位置，则必须传入调用者的句柄地址；不能把 payload 装入被调函数的临时槽后返回该槽。字段来源继续允许 payload ABI；转发链按推断结果选择，既保证根地址不悬空，也保留已有字段读取路径的优化。

HIR 参考执行器独立返回实际 RuntimePlace。ref 初始化、引用返回和普通表达式都清理完整表达式内的其他拥有临时值；借用别名自身不成为额外资源拥有者或清理根。

## 验证与边界

52 个共用源码案例覆盖标量、Copy/拥有型 struct、class 根句柄、深层字段、转发、递归/互递归、局部重借用、替换/移出/恢复、循环跳转、完整表达式临时清理、返回调用只求值一次和最后使用后的来源失效。它们进入实际 C# 输出、独立 HIR 资源和 native O0/O2 四条路径；资源观察器另核对真实对象身份、释放顺序、累计与峰值 payload。

专门测试包含 18 个调用方负例、21 个来源/返回负例、3 项手写资源顺序、2 项借用参数状态检查、IR/capture/句柄 ABI 检查、2 项 C ABI 拒绝、3 项优化分配消除，以及 5 类区间分析回归。区间测试要求返回位置写入和 ref 调用使旧事实失效，避免将负数 remainder 错误改为无符号操作。

Rust 主对照见 `benchmarks/borrow-returns`、`eng/borrow-return-codegen.ps1` 和 `benchmarks/codegen/2026-12-24-borrow-returns.md`。输出及代码生成观察不能代替运行时间、完整存活内存、真实模块迁移或独立健全性评审。
