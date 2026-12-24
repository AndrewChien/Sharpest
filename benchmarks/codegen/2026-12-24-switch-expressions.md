# 标量 switch 表达式与 Rust match 对照

日期：2026-12-24。主对照：Rust。语言、性能及完整内存验收继续进行。

本轮接通 C# 形式的 `value switch { pattern when guard => result }`，选择值限 int/bool，结果接入现有 Copy/Move 和拥有值清理。选择值只求一次，模式按顺序匹配保存的快照；守卫失败保留副作用，只执行选中结果。支持常量、关系、逻辑模式、同类型捕获和穷尽检查。语义与边界见 RFC 0027，示例为 `examples/switch-expressions/Program.sp`。

## 正确性与资源

`eng/verify.ps1` 实际完成 Release 构建，**4,644 项测试全部通过，0 失败/跳过**，**22 个原生示例**全部退出 0。本轮新增 227 项 switch 检查：46 个共用程序分别交给实际 C#、独立 HIR 和 native O0/O2，共 184 项；39 项诊断负例；4 项选中/未选中除零结果的 O0/O2 panic 检查。

共用程序覆盖选择值单次求值、修改原变量后仍匹配快照、守卫顺序、捕获副本、整型极值、bool 全域、逻辑/关系模式、常量检查溢出/unchecked、嵌套、确定赋值、in/ref/out 副作用、拥有结构体与对象、字段覆盖、Option/Result、数组/List/拥有迭代器及循环重入。负例覆盖不穷尽、不可达、模式类型/常量/变量作用域、未初始化/已移动值，以及藏在选择值/守卫/结果中的借用临时来源。

既有数组资源观察测试新增十二条独立手写轨迹，每种 O0/O2 × 真实/强制搬迁分配器组合运行 **154 条**，并继续把备用容量填充为 0xA5。实际 HeapAlloc/HeapFree 回调核对对象身份、精确顺序、累计与峰值活跃 payload；不是仅检查分配和释放总数。新增轨迹包含失败守卫的拥有临时值、未匹配模式的守卫不分配、结果移动、旧目标覆盖、拥有字段、数组、迭代器和循环重入。

首轮定向运行 211 通过/4 失败。四个失败均来自新 `owned_field` 夹具把 Option<Leaf> 放进 Option<Owner>，独立 C# 同样拒绝；修正夹具类型后定向 227 项全通过。随后加入四项 panic 检查，完整回归一次通过。最初两次构建遇到新代码枚举名/局部名错误，代码生成验证器两次误读 Rust 末导出后面的 shim/CRT 或 CC 对齐字节，也一并保留原始日志；最终编译器和证据校验均通过。失败夹具、受测程序集和 TRX 单独归档，不改写为成功记录。

## 直接对照 Rust

四组同任务：稠密常量分派 dense、区间/逻辑模式 ranges、有顺序副作用的守卫 guarded、返回并解包 Result<Owner,int> 的 owned。Rust 使用相应 match、守卫、Box 和显式整型回绕；Sharpest 原始输入为 `.sp`。共 **1,560 个边界输出**通过 C# 探针和 Python 独立整数 oracle 核对，覆盖 13 个 rounds（含 -1、0、65536）和 15 个 seed（含 int 两端值与区间边界）。

Sharpest 为 LLVM 20.1.2、default<O2> / codegen Default (2)；Rust 为 1.98.1，其工具链报告 LLVM 22.1.8、opt-level=2、panic=abort。双方 Windows x64、通用 x86-64，无 LTO/PGO。实际 DLL、同次优化 IR、Rust 汇编和 dumpbin 反汇编全部保留。记录采用执行主机实际带时区时间戳，不把主机 +08:00 的时间冒充用户当地时间。

| 内核 | Sharpest 热点 B | Rust 热点 B | 实际形态 |
| --- | ---: | ---: | --- |
| dense | 167 | 178 | 双方常量表分派，32 B 表内容相同，无实际调用 |
| ranges | 115 | 115 | **115 B 机器码逐字节相同**，无实际调用/临时访存 |
| guarded | 182 | 210 | 双方标量展开，保留依赖于上轮状态的守卫副作用，无实际调用 |
| owned | 491 | 87 | Sharpest 四路向量归约且无实际调用；Rust 标量循环及 allocator shim 调用 |

全部热点均无 alloca/store；除 dense 的只读常量表读取外均无 load。双方 owned 都消除实际对象分配。Rust owned 的 E8 调用由 RVA 0x11C0 指向 0x1280，首指令确为 ret（C3）；不能将全部可能时差仅归因于它，向量化和工具链也不同。较大的向量循环不是性能失败的证据；本轮没有计时，不据此宣称更快。

热点边界优先按 PE .pdata；无展开表的函数按下一导出/已链接符号前最后 ret/ud2 确认，剔除尾部 CC/nop 对齐，避免把 Rust shim 和 CRT 算进最后一个导出。ranges 直接比较该区间的真实字节，而非仅比较文本或指令数。

本批 Sharpest DLL 为 2,560 B、.text 为 987 B，无导入；Rust DLL 为 10,752 B、.text 为 4,120 B，导入 KERNEL32、VCRUNTIME140、UCRT runtime。此处是该构建的映像观察，Rust 包含 DLL 启动代码和相关依赖，未核算部署闭包或测量进程内存，不推导一般应用体积或内存结论。

## 既有代码与离线复核

重新构建 variants、out-parameter 和 borrow-return 三组既有负载，分别 490/210/210 个输出通过独立 oracle；当前 Sharpest 的 .text 分别 4,247/2,072/463 B，与父版本归档逐字节相同。整个 DLL 的时间戳/指纹可能不同，逐字节回归的对象是 .text；旧计时结果保留。

在临时副本上完成十一项篡改拒绝检查：错误输出/预期、缺失/重复记录、主对照/整体验收误标、输出数量、常量表字节、shim 目标、ranges 机器码及优化 IR；原始证据不变。

完整归档位于 `benchmarks/results/2026-12-24-switch-expressions-win-x64/`，包含源码快照、四个受测程序集、完整/定向/失败日志和 TRX、实际 Rust/Sharpest DLL、优化 IR/汇编/反汇编、原生示例及回归副本。归档 manifest 同时记录文件集合与 SHA-256，`--worktree` 对照当前源码身份。

```powershell
# 完整归档、测试计数、实际代码、独立输出与当前源码身份
py -X utf8 benchmarks/results/2026-12-24-switch-expressions-win-x64/verify.py --worktree

# 重新编译与执行四内核（使用新的输出目录）
pwsh -NoProfile -File eng/switch-expression-codegen.ps1 -OutputDirectory artifacts/switch-new
py -X utf8 eng/verify-switch-expression-codegen.py artifacts/switch-new
```

本轮没有新增计时、独立进程内存、GC 比较或构建时间验收。后续继续推进直接负载模式与错误传播，以及无法消除的实际分配/对象寿命任务；Rust 仍为首要参照，完整项目保持进行中。
