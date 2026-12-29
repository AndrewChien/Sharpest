# 对照工程与结果解释

Span 原地反转见[复现入口](span-reverse/README.md)：Rust slice::reverse 主对照、显式交换控制、完整结果及实际堆请求；不据代码区间长度推导速度。

Span 原地填充与清空见 [复现入口](span-fill/README.md)：Rust 主对照、显式逐元素控制、完整结果和实际堆请求；完整值／资源与原生完整调用计时分开复核；早期范围见[Span填充](../docs/2026-12-27-Span填充与清空.md)，扩展矩阵、全部逐项结果与采用决定见[小结构体填充](../docs/2026-12-27-小结构体填充.md)。

拥有输出内部值返回实验见 [测量入口](owned-output-return/README.md) 与 [专题记录](../docs/2026-12-27-拥有输出值返回.md)：Rust主对照、完整返回的无损重放、逐项回退保护及实际采用决定。

双值视图搜索见 [IndexOfAny 基准](index-of-any/README.md)：Rust SSE2 主对照、标量控制、完整值与有界读取检查，以及使用独立源码树的完整 CSV 采用实验。数值与剩余差距统一记录在 [专题](../docs/2026-12-27-双值视图搜索.md)。

新增字符串追加修正实验：三个候选均拒绝，生产编译器保持原版。第三候选总体优于 Rust，但固定片段相对 Current 最坏回退 16.1%，完整逐项时序、失败 LLVM 诊断与三批原始证据见 codegen/2026-12-24-bounded-copy.md。现行 eng/measure-bounded-copy.ps1 拒绝用生产源码冒充候选，重建需隔离恢复归档源码。

新增动态长度套件：`eng/measure-append-lengths.ps1` 与 `append-lengths/protocol.md`。Rust 主对照的四十项总体耗时比为 1.025155，相对短复制前生产版有 23 项明确回退；105 个独立原生 EXE 与 252 份原 DLL 堆观察分别报告进程峰值和逻辑请求。完整范围及不利结果见 `codegen/2026-12-24-append-lengths.md`，不能用上轮固定片段收益替代一般动态长度验收。

**Rust 是性能、内存占用和生成代码的主要参照；.NET JIT/NativeAOT 仅作补充比较。** 当前实验包括：`integer-kernel` 记录包含启动的端到端 smoke；`steady-state` 在独立宿主进程内预热后比较整数与 Copy struct，同时补充 .NET；`owned-objects` 直接比较唯一 class / Rust Box 及 in/ref / Rust 引用的输出、布局、分配和机器码，并作单进程计时 smoke；`two-phase-borrows` 和 `assignment-expressions` 核对借用/赋值的代码生成。递归 borrowed 负载双方已保留实际堆分配，独立内存、字符串、集合、泛型、线程、异步和真实模块的完整基准仍未建立，根设计第 17.8 节验收未完成。

现行 Sharpest 基准输入统一使用 `.sp`，共享输入的 .NET 项目通过显式 `Compile` 项引用。旧批次与历史报告保留测量发生时的文件名和指纹，详见[基准证据与归档](../docs/基准证据与归档.md)。

`results/` 是本机忽略目录，原始样本、实际二进制、日志、源码快照及指纹不随 Git 检出。Git 保留基准输入、宿主、可复用脚本与结果总结。以下历史命令若引用固定旧批次或候选产物，需要先恢复独立归档；普通构建和回归测试不依赖这些历史文件。

当前 .NET 宿主与 NativeAOT 运行时要求统一为本机安装的 **10.0.10**，SDK 继续由根 `global.json` 固定为 10.0.302。两个 NativeAOT 基准保留该版本 ILCompiler 的 NU1903 安全审计警告；详见[版本调整记录](../docs/2026-12-25-dotnet-runtime.md)。下文旧批次的运行库版本是测量环境记录，不是当前构建要求。

## 同步 CSV 完整调用成本：2026-12-26

固定编译器和库，以单次调用完成输入复制、全部解析、字段消费/保存与释放；24 项非空 Sharpest/Rust 耗时比 0.882078、校正上界 0.883689，两个空调用仍慢约 28%/40%。116 份实际堆观察、大型拥有字段保存和 21 个独立原生进程内存分别报告，不推导一般内存胜出。原始输入、所有计时输出、实际 DLL 和失败准备均冻结，见[基准入口](csv-scan/README.md)与[专题记录](../docs/2026-12-26-同步CSV完整调用成本.md)。

## 单次记录运行成本：2026-12-25

复用含新旧两个导出的同一 Sharpest/Rust DLL，原生单次接口十八项非空总体耗时比 0.909566、校正上界 0.914553；空输入仍慢约 7.5%。同一 Sharpest DLL 的单次/四次接口耗时比 0.245737，是减少扫描/调用的协议收益。28 个计时进程、234,355,968 个完整字段及 21 个独立原生内存进程另行核验，内存不混入 CLR 宿主；小差额仍包含输入和映像。方法、逐项结果及限制见[单次记录成本](../docs/2026-12-25-单次记录成本.md)，完整语言与 GC 竞争验收继续未完成。

## 单次记录结果 ABI：2026-12-25

新增复制输出 out int 导出与等价 Rust 单次结果接口，一次调用取得完整记录汇总。新旧九种配置共核验 51,039 条完整记录/204,156 个字段，另有输入/输出保护页、别名、非法描述符及实际文件调用；本批不计时，不沿用旧四次扫描结果宣称性能。方法及证据入口见[单次结果专题](../docs/2026-12-25-单次记录结果.md)。

## 记录解析调用路径：2026-12-25

复用冻结 Sharpest/Rust DLL，在同一进程交错测量原生函数指针、.NET delegate 与 calli。原生路径是主报告，十八项非空总体耗时比 0.818716、校正上界 0.820750；空输入仍慢约 17.34%。十四个进程与全部 117,177,984 个输出保留，CPU 时间粒度和托管入口限制明确披露。这不是编译器变更或 GC 实现竞争，原先未通过的独立进程批次保持原样；方法、逐项结果和冻结复核见[记录调用路径专题](../docs/2026-12-25-记录调用路径.md)及[采样工具](int32-records/paired-host/README.md)。

## 严格 UTF-8 与标量解码：2026-12-24

`eng/utf8-codegen.ps1` 构建 Sharpest 源码库与 Rust 标准库主对照；双方各完成 3,108,854 次结果核验，Python 严格 codec 独立重放通过。完整缓冲区共 360 个输出，另有 60 份原产物堆观察；ASCII、中文、混合 Unicode 分别记录 UTF-16 码元数，没有用英语推导普遍节省。实际 DLL、IR、反汇编和测试归档见 `codegen/2026-12-24-utf8.md`。未计时，不代表 string/E06 或整体 Rust 性能/内存验收完成。

## 字节缓冲区基础：2026-12-24

`eng/byte-codegen.ps1` 构建 byte/u8 校验和与十进制 ASCII 扫描两项 Rust 主对照。独立验证 200 个边界输出、72 份指纹、六组布局和 12 份原产物堆观察；byte 步长 1 B，Option<byte> 占 2 B，两侧相同。六套旧基准的 4,100 输出与 Sharpest .text 回归通过。本轮没有计时或完整进程内存结论，不代表 string/Unicode/E06 已完成，见 `codegen/2026-12-24-bytes.md`。

## Option / Result 活动分支值：2026-12-24

`pwsh -NoProfile -File eng/variant-codegen.ps1` 已扩展为 scalar、fields、niche、both、owned、boolean、embedded 七项，核对 490 个输出和十四组布局；RFC 0024 压缩后的 Option<bool> 为 1 B，Option<Owner>/Result<Owner,Node> 为 16 B，十四组大小/对齐与本批 Rust 相同，见 `codegen/2026-12-24-variant-niches.md`。以下保留最初批次：scalar、fields、niche、both、owned 五项覆盖标量、Copy struct、唯一对象、双拥有分支和失败前缀清理。`py -X utf8 eng/verify-variant-codegen.py <新结果目录> --save` 独立核对 350 个输出、56 项源码/产物指纹和布局探针。Option<Node> 两侧均 8 B；Option<bool> 为 2/1 B，Option<Owner> 和 Result<Owner,Node> 均为 24/16 B。fields 的 Sharpest 循环仍标量，Rust 已向量化；其余可消除分配的任务允许双方消除，不强制保留 new/Box。本轮没有计时或进程内存结论，详见 `codegen/2026-12-24-variants.md`。

## out 初始化与 Try 工厂：2026-12-24

`pwsh -NoProfile -File eng/out-parameter-codegen.ps1` 直接对照 Rust Option/Result 工厂，`py -X utf8 eng/verify-out-parameter-codegen.py <新结果目录> --save` 独立核对 210 个输出及 51 项源码/产物指纹。输入分别覆盖成功/失败标量、逐字段输出和拥有集合有效前缀；双方允许正常消除输出槽和分配。标量/Copy struct 热点都无 alloca、load/store 或实际分配；拥有集合保留真实缓冲区与节点分配。实际函数代码 Sharpest/Rust 为 491/492、567/584、760/782 B，不能作为性能或内存达标证明。本轮没有计时或进程内存测量，详见 `codegen/2026-12-24-out-parameters.md`。

## 集合重分配：2026-12-24

`eng/reallocation-codegen.ps1` 直接对照 Rust Vec 的 int 动态增长和缩容，连同三个集合历史负载重建批次共核对 700 输出。`eng/measure-reallocation.ps1` 对新 Sharpest、真实上一提交编译器生成的同一负载及 Rust 运行 21 个进程，40,320 个计时输出通过核验。65,536 元素 grow/shrink 的 Sharpest/Rust 成对几何耗时比为 0.8266/0.8359，相对旧版为 0.5493/0.7177；257 元素未确认收益。没有新增进程内存结论，见 `codegen/2026-12-24-reallocation.md`。

## 显式消费迭代：2026-12-24

`pwsh -NoProfile -File eng/iteration-codegen.ps1` 直接对照 Rust `Vec::IntoIter`，覆盖构造后提前跳出、数组转交、内嵌拥有 struct 的部分字段移动。两个批次各 210 输出、57 指纹独立核验。实际消费 helper 为 Sharpest 200 B、Rust 238 B；Sharpest 无迭代临时存储和重复越界终止调用。迭代器句柄分别 16/32 B，不能据此推导速度或完整内存优势。九套旧机器码逐字节不变；本轮无计时或进程内存测量，见 `codegen/2026-12-24-iteration.md`。

## 集合消费为数组：2026-12-24

`pwsh -NoProfile -File eng/into-array-codegen.ps1` 直接对照 Rust `Vec::into_boxed_slice()`。full/spare/entries 三个内核覆盖满容量、运行时部分前缀和内嵌拥有 struct；210 个输出、57 项源码/产物指纹由 `eng/verify-into-array-codegen.py` 独立核对。保存真实 DLL、优化 IR、反汇编与布局，并确认八套历史 Sharpest 机器码逐字节不变。满容量不新增分配，缩容当前采用分配/复制/释放；实际 Rust 使用 realloc，不能宣称两者分配路径等价。没有计时或进程内存结论，见 `codegen/2026-12-24-into-array.md`。

## 拥有赋值结果与堆内聚合：2026-12-24

`pwsh -NoProfile -File eng/assignment-expression-codegen.ps1` 比较赋值表达式、显式展开和 Rust。heap_embedded 初批 Sharpest 保留 40、4、4 B 分配点而 Rust 全消除；非 Copy struct 改为逐字段存储后双方该内核均消除实际分配与 alloca。两批各 117 个保存输出与 59 项指纹由 `eng/verify-assignment-expression-codegen.py` 独立核对。失败和修复批次分别保留，详见 `codegen/2026-12-24-assignment-expressions.md`；没有该小函数的计时或独立进程内存结论。

owned-objects 的 transfer_owned 现使用 `Leaf retained=current.Left=current.Right`。当前可用于 smoke 比较的结果为 `results/2026-12-24-assignment-expressions-post-verification-win-x64`：六项共 600 个输出正确，transfer_owned 比值 1.0084、borrowed 1.0768；仍无跨进程区间。初次 `2026-12-24-assignment-expressions-win-x64` 与回归重叠，timing-status.json 明确排除其计时结论，原始数据继续保留。Sharpest 此六项 suite 的 .text 与上轮字段赋值批次相同，不能把批间波动归因于新语法或标量存储改动。

## 唯一对象直接对照：2026-12-23

`pwsh -NoProfile -File eng/owned-objects.ps1` 构建受测 Sharpest/Rust DLL、同次 Rust IR/汇编、双方实际 DLL 的反汇编与布局探针；每个结果目录保存编译器/工作负载源码快照和产物指纹。双方同算法、同 payload 声明次序、同目标/x86-64/O2；LLVM 版本和默认特性/成本模型仍有差异，不额外使用 LTO/PGO。

| 批次 | Sharpest 中位数 ms | Rust 中位数 ms | Sharpest/Rust | 定位 |
| --- | --- | --- | --- | --- |
| `2026-12-23-owned-objects-initial-win-x64` | 3.6178 | 0.1712 | 21.1320 | Rust 已消除物理分配，Sharpest 保留 Windows 堆调用 |
| `2026-12-23-owned-objects-allocator-win-x64` | 0.1118 | 0.1748 | 0.6396 | 正确表达 allocator 契约后双方均消除物理分配 |

每批验证 70 个边界输出及 30 个计时输出；计时为同一 PowerShell 宿主中的随机交错 15 对、每次 100,000 轮，原生委托边界包含在内。仅为单进程 smoke，无独立进程置信区间，不并入两项稳态的几何均值，不以这两个批间中位数生成改进置信结论。没有给 Rust 单独添加 black_box，也不强制它保留可消除的分配。

双方布局为句柄 8 字节/对齐 8，payload 16 字节/对齐 4，字段偏移 0/4/8。这不计 allocator 元数据、驻留页、运行库或独立进程工作集。正式优化后内核没有实际堆分配，因此不能把该例当作分配吞吐或堆内存验收；测试中的可观察分配/释放轨迹属于另一类仪器化正确性验证。

当前批次 evidence-verification.json 核对 46 项源码/产物指纹、15 对计时输入输出和双方布局；另外确认新编译器的原有 integer/structs DLL 的整个 .text 节与此前实测批次字节相同。机器码细节、未采用候选与限制见 `codegen/2026-12-23-owned-objects.md`。

## 借用递归直接对照：2026-12-23

同一 owned-objects 入口新增 borrowed 导出，包含对象构造、ref 修改、深度 5 的只读二叉递归和轮末释放。Rust 使用 Box<Node>、&mut Node 与 &Node；双方都可正常优化，没有单边强制保留分配。oracle 以模线性系数替代被测递归验证所有输出。

| 批次 | Sharpest ms | Rust ms | Sharpest/Rust |
| --- | --- | --- | --- |
| `2026-12-23-borrowed-objects-initial-win-x64` | 14.9822 | 13.9363 | 1.0750 |
| `2026-12-23-borrowed-objects-contract-win-x64` | 14.5645 | 13.7140 | 1.0620 |
| `2026-12-23-borrowed-objects-payload-win-x64` | 15.2720 | 14.7723 | 1.0338 |

每批每项 100 个输出通过，计时为 15 对单进程样本，不从批间中位比推导显著收益，不并入两项稳态几何均值。实际 Rust 热点揭示 Sharpest 最初的句柄二次解引用；准确表达借用属性并对 in class 直接传 payload 后，句柄间接访问、句柄 alloca 和空 drop 消除，双方递归字段读取现为直接 payload 访问。ref class 仍能替换调用者句柄。

双方 borrowed 循环正式机器码均保留 16 字节分配/释放；它们没有给出 allocator 元数据、独立进程工作集或堆高水位。最新批的 owned 项仍为可消除分配，中位数 0.1119/0.1746 ms，单列解释。基准小输入另在 HIR/native 开发/发布观察产物核对 4 次分配/释放及输出 16039；观察产物不同于正式计时产物。详细证据见 `codegen/2026-12-23-borrowed-objects.md`。

同一 payload 批次随后补充 7 进程采样，原始 smoke summary 保持不变，process-sampling 子目录保存协议、脚本快照、result-0 至 result-6 和 analysis.json。两个对象负载共 1,400 个输出通过；当前结果优先使用这组进程级统计：

| 负载 | Sharpest 中位 ms | Rust 中位 ms | 中位比 | 进程成对均值比 | 校正单侧 bootstrap 上界 |
| --- | --- | --- | --- | --- | --- |
| owned | 0.1118 | 0.1748 | 0.6396 | 0.6381 | 0.6434 |
| borrowed | 14.7875 | 13.8837 | 1.0651 | 1.0635 | 1.0879 |

每个案例/实现/进程 15 个样本，以独立进程的成对比值均值为单位，10,000 次 bootstrap；两个比较采用 Bonferroni 校正，单侧分位为 97.5%。独立 verify-analysis.mjs 核对 210 对计时输出及全部统计，并枚举 7^7=823,543 个组合；精确上界为 0.6436/1.0880。7 进程仍有有限样本覆盖率限制，不能解释为所有环境的保证。borrowed 的当前差距按约 6.5% 报告，不能挑选单进程的 3.4%。

复现可对全新对象结果目录运行：

```powershell
pwsh -NoProfile -File eng/owned-objects.ps1 -OutputDirectory benchmarks/results/my-owned-run
pwsh -NoProfile -File eng/measure-owned-objects.ps1 -InputDirectory benchmarks/results/my-owned-run -Processes 7
```

采样前后检查全部原有源码/产物指纹，拒绝覆盖现有 process-sampling 目录。对象统计不与此前 integer/structs 的几何均值混算，没有独立内存报告，FullAcceptance 保持 false。

## class 拥有字段直接对照：2026-12-23

同一 owned-objects 入口新增 nested 导出：Pair 拥有两个 Leaf，替换左字段后做深度 5 的只读递归，对应 Rust Box<Pair> 和两个 Box<Leaf>。初版和初始化修复后的每批各 100 个输出正确，两方正式产物每轮均保留四次分配；Leaf/Pair payload 分别为 4/24 B，字段偏移一致。

| 批次 | Sharpest ms | Rust ms | Sharpest/Rust |
| --- | --- | --- | --- |
| `2026-12-23-recursive-owned-fields-win-x64` | 25.8386 | 26.0430 | 0.992151 |
| `2026-12-23-recursive-owned-fields-initialization-win-x64` | 25.3841 | 25.5159 | 0.994835 |

修复区分了字段初始化与替换，去掉两条空初值清理路径；Sharpest 的 nested 函数字节数由 300 降至 263。函数大小只描述 PE 边界，helper/失败路径分摊不同，不能当作程序总大小或速度胜出的证明。单进程计时没有跨进程区间，也不提供批间显著提速结论；现有多进程脚本的统计家族仍只覆盖 Owned/Borrowed。

`py eng/verify-recursive-owned-fields.py <结果目录>` 默认只读核对 54 项源码/产物指纹、30 个保存的 nested 输出、样本中位数、实际被反汇编的 DLL、保留分配点、布局及 PE 范围。保存的报告和原核验器源码快照位于各结果目录。小输入四轮 seed=7 另由 HIR/native 观察器核对输出 53985、16 次分配/释放、累计 payload 144 B 和峰值 36 B；未计入 allocator 元数据、碎片、栈、宿主和工作集，完整内存验收仍未通过。细节见 `codegen/2026-12-23-recursive-owned-fields.md`。

## 拥有型 struct 直接对照：2026-12-23

同一 `eng/owned-objects.ps1` 增加 `inline_owned`：Sharpest 内嵌 struct 拥有两个 Leaf，对左字段替换后做深度 5 递归只读计算，Rust 对应内嵌 `#[repr(C)] InlinePair` 与两个 Box。双方聚合均为 24 B、align 8、偏移 0/8/16；正式优化 IR 和实际 DLL 每轮均保留三次 4 B 分配，没有聚合堆对象。四轮 seed=7 的 HIR/native 观察版输出为 53985，12 次分配/释放、累计 payload 48 B、峰值三对象/12 B。

原始批次 `results/2026-12-23-owned-structs-win-x64`：inline_owned 的单进程中位耗时 Sharpest/Rust 为 21.6275/23.4283 ms、比值 0.9231357，每项 100 个输出正确。Python 独立复核 54 项指纹、30 个保存计时输出、统计、布局、保留分配与 PE 范围，命令为 `py eng/verify-recursive-owned-fields.py --kernel InlineOwned <结果目录>`；同目录保存核验器快照。机器码与未完成项见 `codegen/2026-12-23-owned-structs.md`。

这次结果仅为单进程 smoke，不替代原 borrowed 七进程差距，不并入其他套件几何均值，也没有独立进程内存/allocator 开销结论。现有 `eng/measure-owned-objects.ps1` 的统计家族仍只有 Owned/Borrowed；InlineOwned 和 Nested 尚无进程级区间。

## 字段移出直接对照：2026-12-24

同一入口增加 partial_owned：从内嵌 InlinePair 移出 Left，继续借用 Right 与提取值做深度 5 递归，最后分别清理。Rust 对应同形 struct、两个 Box 和部分移动；正式优化 IR/实际 DLL 双方每轮均保留两次 4 B 分配，并消除聚合存储和清理所需临时状态。四轮 seed=7 的 HIR/native 观察版输出为 52385，八次分配/释放、累计 payload 32 B、峰值二对象/8 B。

批次 `results/2026-12-24-partial-owned-fields-win-x64`：partial_owned 中位耗时 Sharpest/Rust 20.7380/20.5527 ms、比值 1.0090158。五项各 100 个输出正确；Python 分别独立复核 partial_owned、inline_owned、nested 保存的 30 个计时输出、54 项指纹、统计、布局、分配与 PE 范围。核验入口为 `py eng/verify-recursive-owned-fields.py --kernel PartialOwned <结果目录>`，快照与三份报告保留。

同批 borrowed 的较差比值 1.1025144、inline_owned 的 0.9941395 也如实保留；原有多进程差距继续作为独立证据，不由新 smoke 替代。当前无新进程级区间或独立内存结论；全部同批结果及实际机器码分析见 `codegen/2026-12-24-partial-owned-fields.md`。

## 稳态批次：2026-12-23

当前主对照结果为 `results/2026-12-23-storage-lifetime-win-x64/summary.json`、`rust-primary-analysis.json` 与 `result-0.json` 至 `result-6.json`。本批在接入源码存储生命周期后重跑；Sharpest 目标机器代码生成级别为 Default（2），与其 O2 IR 管线和 Rust opt-level=2 的名义配置对齐。使用保守 CFG 区间分析后的编译器，每条余数只有在程序点证明左值非负、右值为正整数字面量时才采用 urem。算法与回归边界见 `docs/rfcs/0002-integer-range-analysis.md`。

| 案例 | Sharpest 中位数 ms | Rust 中位数 ms | Sharpest/Rust 中位比 | 进程成对均值比 | Rust 校正单侧上界 |
| --- | --- | --- | --- | --- | --- |
| integer | 16.8885 | 20.7277 | 0.8148 | 0.8109 | 0.8142 |
| structs | 11.2893 | 10.5766 | 1.0674 | 1.0708 | 1.0807 |

两项成对均值比的几何均值为 **0.9318**，跨案例联合按进程重采样的校正上界为 **0.9369**，在本批 1.10 探索门槛内。中位数与成对均值比是不同统计量。整数中位耗时比 Rust 低约 18.5%，结构体仍比 Rust 高约 6.7%；两个合成案例不能解释为所有任务已经达到最终语言目标。与生命周期改动前 O2 基线相比，整个 Sharpest DLL 的 .text 节字节相同，记录见 `codegen-baseline-comparison.json`；本次计时变化不解释为新优化收益。

.NET 补充中位数：integer 的 JIT/NativeAOT 为 17.5630/17.5835 ms，structs 为 16.3685/34.5181 ms。完整补充比率和独立校正结果保存在报告的 `SupplementalDotnet`，不参与 Rust 主目标判断。

这批运行在 i9-9900、Windows 10.0.26300 x64、高性能电源方案、.NET SDK 10.0.302/运行库 10.0.14 上。Sharpest 使用 LLVM 20.1.2、x86-64、default<O2>，目标代码生成级别 Default（2）；Rust 1.98.1 使用 LLVM 22.1.8、x86-64、opt-level=2。名义优化级别一致不表示管线和成本模型一致。温度、CPU 频率和后台负载没有锁定。工具链配置、源码与二进制指纹保存在 summary.json，每个进程另记录 GC 设置与 DOTNET_/COMPlus_ 环境覆盖。JIT 沿用该宿主默认配置，可能使用其他宿主 CPU 特性。

复现需要 PowerShell 7 和现有原生工具链：

```powershell
pwsh -NoProfile -File eng/steady-state.ps1 -Processes 7
# 可指定全新目录；脚本拒绝覆盖非空结果/产物目录
pwsh -NoProfile -File eng/steady-state.ps1 -Processes 7 -OutputDirectory benchmarks/results/my-steady-run
```

默认创建带时间戳的结果目录，以及 `artifacts/steady-state/<结果目录名>` 下的独立产物。主对照脚本固定目标 x86_64-pc-windows-msvc、x86-64、空额外特性和 default<O2>，拒绝不匹配的 Sharpest 环境覆盖。编译器本身仍允许 SHARPEST_TARGET_CPU、SHARPEST_TARGET_FEATURES、SHARPEST_LLVM_PASSES 实验设置；此类结果须另列配置。

每批自动生成 `sharpest.ll`（优化前）、`sharpest.codegen.ll`（实际 LLVM 管线后/指令选择前）、`rust.ll`、`rust.s`，并通过 `eng/inspect-codegen.ps1` 保存实际 Sharpest/Rust DLL 反汇编、PE 元数据及指纹。Rust 的 IR/汇编和 DLL 来自同次 rustc 调用；双方另有引用受测源码的布局探针。实际热点和布局分析见 `codegen/2026-12-23-rust-primary.md`。

当前批次另存 `evidence-verification.json`，核对源码、样本、二进制和反汇编工具 SHA-256、210 组四实现样本的输入/输出一致性，以及 10 项 IR/反汇编/元数据/布局文件。该记录核对证据一致性，不替代计时宿主逐次执行的独立 oracle，也不增加性能或内存验收覆盖。

## 稳态采样和统计含义

每个案例 5,000,000 次迭代，7 个独立宿主进程，每进程每实现 15 个样本。每个实现先调用 48 次，再等待分层编译并额外调用 8 次；输入使用固定种子，计时顺序在各 block 内随机交错。Sharpest 与 .NET 共用 Kernels.sp（.NET 工程通过显式 Compile 项引用）；Rust 逐项实现相同算法。独立 oracle 使用较宽算术和扁平状态核验每个计时输出，另验证小输入和带符号种子。JIT 采用托管委托调用，三个原生库通过 C ABI 委托调用，边界开销包含在 native 计时内。启动、加载、oracle 和统计开销在窗口外。

以 Sharpest/Rust 为主比较，按进程/block 配对，先计算每进程成对耗时比均值，再以独立进程为单位做 10,000 次 percentile bootstrap。几何均值为各案例成对均值比的几何均值；其重采样对所有案例使用同一组进程索引，保留跨案例相关性。固定套件种子和案例/基线序号，避免进程随机字符串哈希。Rust 两案例与一个几何均值共三项，Bonferroni 家族 alpha=0.05，每项单侧约 98.3333% 分位；几何均值上界 ≤ 1.10 才标记本批探索门槛通过，单项 > 1.25 单独标记审查。

JIT/NativeAOT 另作补充家族：两案例乘两个对照共四项，单侧 98.75% 分位；每项上界 < 1 才通过其补充速度门槛。不声称 Rust 与 .NET 两家族合并的总体置信水平。7 个进程仍有有限样本 bootstrap 覆盖率限制，需要更多工作负载和独立环境复验。

统计由 `eng/analyze-steady-state.ps1` 独立生成 `rust-primary-analysis.json`。对历史批次重分析时使用原报告的套件快照，保留原始样本和 summary，记录其指纹；这是事后协议修正，不能包装成新的预注册实验。标为 INVALID 的批次拒绝分析。`pwsh -NoProfile -File eng/test-steady-state-analysis.ps1` 验证 Rust 主目标失败不会被 .NET 获胜遮蔽，以及已知几何均值、最差项、smoke、缺样、重复和无效输入。

不足 7 进程时仅标记 smoke：不提供置信上界或速度通过结论。所有四种实现、失败和不确定结果均保留；套件缺失项不能用这两个案例补足。

这些内核没有实际堆分配，不会证明优势来自消除了 GC。宿主分配量/collection 计数只属于 JIT 宿主，不能当作 NativeAOT 运行时或 native allocator 统计。所有库加载在同一进程中，其总工作集不能用来比较独立部署内存；分配/回收、部署体积与构建等待需要单独的等价工作负载。

## 历史证据与无效结果

| 目录 | 解释 |
| --- | --- |
| `2026-12-23-steady-state-win-x64` | 优化前的有效历史观察：integer 中位比约 1.18，未达标；旧的逐样本 bootstrap 未做进程聚类和多重比较校正，不作为当前校正门槛通过证据 |
| `2026-12-23-range-safe-smoke`、`2026-12-23-range-safe-full` | **无效**：前序区间分析漏掉局部重新赋值，参见各自 INVALID.md；旧 FormalCasePass 字段全部作废，原始数据未删除 |
| `2026-12-23-cfg-range-smoke` | 修正实现与采样脚本的单进程冒烟；没有置信结论 |
| `2026-12-23-cfg-range-win-x64` | 有效历史批次；原始 summary 未改，另存 Rust 主协议事后重分析和实际 DLL 反汇编 |
| `2026-12-23-rust-primary-win-x64` | 配置未完全对齐的历史探索批次：Sharpest 目标机器级别为 Aggressive（3），Rust 为 O2；原始数据和统计保留，不作为当前 O2 主比较结论 |
| `2026-12-23-rust-o2-aligned-win-x64` | 两案例、7 进程 O2 基线，Sharpest 目标机器级别已修正为 Default（2）；原始数据保留 |
| `2026-12-23-bool-byte-win-x64`、`2026-12-23-bool-ssa-byte-smoke` | 布尔表示候选的完整/单进程探索；均已回退，不作为默认编译器收益，见 `codegen/2026-12-23-bool-representation-experiments.md` |
| `2026-12-23-storage-lifetime-win-x64` | 当前加入源码存储生命周期后的两案例、7 进程主对照；完整语言验收仍未完成 |
| `2026-12-23-owned-objects-initial-win-x64` | 有效的单进程失败观察；唯一 class 未消除堆调用，约 21.13 倍 Rust 耗时，保留源码快照 |
| `2026-12-23-owned-objects-allocator-win-x64` | 唯一 class / Rust Box 代码生成对照与单进程 smoke；双方均消除本例分配，不是实际堆分配或内存门槛通过 |
| `2026-12-23-borrowed-objects-initial-win-x64` | 新递归借用负载，双方保留分配；单进程比值 1.0750，保留句柄间接访问等初始差距 |
| `2026-12-23-borrowed-objects-contract-win-x64` | 借用 LLVM 参数属性候选，单进程比值 1.0620，无跨进程收益结论 |
| `2026-12-23-borrowed-objects-payload-win-x64` | in class 直接传 payload；保留单进程比值 1.0338，另有 7 进程中位比 1.0651 和进程级校正区间；独立内存仍缺 |
| `2026-12-23-recursive-owned-fields-win-x64` | class 直接拥有两个 class 字段，与 Rust Box 对照；初版单进程比值 0.992151，包含初值空清理冗余 |
| `2026-12-23-recursive-owned-fields-initialization-win-x64` | 去掉初值空清理；单进程比值 0.994835，未提供跨进程或显著提速证据 |
| `2026-12-23-owned-structs-win-x64` | 拥有型 struct / Rust 内嵌含 Box struct 直接对照；inline_owned 单进程比值 0.923136，布局与保留分配对齐，完整性能/内存未验收 |
| `2026-12-24-partial-owned-fields-win-x64` | 字段移出 / Rust 部分移动直接对照；partial_owned 单进程比值 1.009016，borrowed 同批较差比值 1.102514 一并保留，无新进程级结论 |

早期 smoke、skylake/O3 探索也不作为当前通过证据。后续固定这些输入/算法继续扩展实际分配与共享图、文本、真实模块，遇到回归时保留原始结果。

UTF-16 默认 Int32 转换的原始转换器、同源码 C#、Sharpest/Rust O0/O2 全输入与实际堆验证见 [UTF-16 Int32](utf16-int32/README.md)；该验证不提供新计时或进程总内存结论。

struct 显式构造与只读成员的同源码 C#、Sharpest/Rust O0/O2 全输入、实际 DLL 与堆请求验证见 [struct 构造](struct-constructors/README.md)；无新计时或进程总内存结论。

## 含启动的早期基线复现

在 Windows x64、已安装 MSVC 与 Windows SDK 的环境执行：

```powershell
.\eng\baseline.ps1 -Samples 7
```

Sharpest 与 NativeAOT 共享同一份 C# 表面源码；Rust 提供逐项对应的整数循环。输入是 5,000,000 次迭代，结果由进程退出码报告。三个实现必须得到相同退出码，否则脚本失败。

编译器固定为根目录工具链清单与项目声明的版本。Sharpest 发布态采用 LLVM O2，Rust 使用 opt-level=2、panic=abort、x86-64 基线；NativeAOT 使用发布构建、速度优先与 x86-64 基线。不同优化器与运行库的配置并不构成严格等价优化预算。

## 2026-12-23 首批记录

原始数据：`results/2026-12-23-integer-kernel-win-x64.json`。

本机：Windows 10.0.26300 x64，Intel Core i9-9900；.NET SDK 10.0.302；NativeAOT 运行库 10.0.14；Rust 1.98.1（自身 LLVM 22.1.8）；Sharpest LLVM 20.1.2。原生链接使用本机 MSVC 14.51.36248.0 与 Windows SDK 10.0.26100.0，链接器和 SDK 尚未封装为完全固定的可分发工具链。

| 实现 | 返回值 | EXE 字节 | 7 次运行中位数（ms） | 峰值工作集范围（字节） |
| --- | --- | --- | --- | --- |
| Sharpest | 59776 | 2,560 | 38.27 | 3,833,856 |
| C# NativeAOT | 59776 | 1,041,920 | 42.79 | 8,548,352–8,556,544 |
| Rust | 59776 | 122,880 | 41.03 | 4,509,696–4,513,792 |

这些数字只是这一份程序、这一台机器和这一轮运行的记录。Sharpest 原型几乎没有标准运行库功能，产物大小优势不能外推到相同功能的真实应用。短进程的工作集包含映像和系统开销，不能代替存活堆或分配统计。

## 早期含启动基线的限制

计时包含进程启动；各实现只预热一次后顺序采样；没有控制电源、温度和后台负载；没有随机交错运行，也没有置信区间。构建数据包含不同的还原/驱动/链接和缓存状态，因此保留为原始观察，不用于构建速度比较。

Windows 峰值工作集通过持有进程句柄并查询 K32GetProcessMemoryInfo 读取。该指标与私有提交、存活堆、分配字节和 RSS 的含义不同。脚本读取失败会报错，不会把缺失值当作 0。

新的稳态批次已补齐预热、随机交错、独立输出验证、进程级区间和多重比较；以上含启动基线的原始限制仍保留。后续继续增加实际工作负载、分阶段构建计时和 allocator/布局信息，不计算“已达到 Rust 级”的全套总成绩。

[完整对象初始化](object-initialization/README.md)复用独立拥有调用与完整CSV，比较父版清零、候选完整覆盖与Rust；采用条件、逐项结果和语义边界见对应记录。

[从末尾扫描](sequence-loop-bounds/README.md)提供六个完整序列调用、Rust主对照、校准堆观察与固定原生时序协议；逐项结果和采用决定见对应文档。

拥有元素原地反转的独立构建／完整值／资源复核入口见[owned-span-reverse](owned-span-reverse/README.md)，直接对照Rust唯一Box句柄及内嵌拥有结构体的slice::reverse；该入口不计时，不依赖历史产物。

[外部可写缓冲区](writable-exports/README.md)对照 Sharpest／Rust O0/O2 的相同 C ABI，宿主直接提供转换目标，逐项检查严格转码、失败保持、完整缓冲区和顺序别名输出；另提供流式独立输出的原生 A/A＋Rust 计时、逐调用完整比较、冻结协议和负控制，进程内存尚未验收。

用户方法可选参数的源码、Rust 原生对照及冻结重放入口见 [optional-arguments](optional-arguments/README.md)。

[序列扫描逐次／批量对照](sequence-batches/README.md)复用六种扫描，新增普通 `.sp` 批量入口及独立 Rust 原生宿主，冻结双 Rust 基线的六角色双路径、长窗口、六族 A/A、完整输出和目标模块资源协议；资格失败保持诊断，不替代 GC 或完整语言验收。
