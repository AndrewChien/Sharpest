# Sharpest

Sharpest 是一门正在实现的原生语言：尽量使用 C# 语法，通过静态所有权和借用规则管理资源，并以 LLVM 生成机器码。目标优先级依次是运行性能、内存占用、C# 迁移成本和构建速度，完整约束见根目录的 `Sharpest-完整设计方案.md`。

**Rust 始终是运行性能、内存占用和代码生成质量的主要参照，.NET JIT/NativeAOT 仅作补充比较。** 按固定代表套件验证 Sharpest/Rust 耗时、布局、分配与存活内存，热点反汇编直接与 Rust 对齐。GC 不再是禁止项；当前主线仍采用原生所有权/借用与确定性释放，可选 GC/混合策略尚未实现。编译器宿主使用 .NET，成本单独计量。完整门槛见根设计第 2.1、17.5 和 17.8 节，目前尚未通过。

Sharpest 源码统一使用 **`.sp`** 后缀，CLI 不再接收 `.cs`。迁移已有 C# 代码时，先将源文件改名为 `.sp`，再处理 Sharpest 语义差异。编译器实现、测试宿主及 .NET 对照仍使用 `.cs`。

**当前是早期原型。** 已接通 `.sp → Roslyn 解析 → 自有绑定/HIR → CFG/LIR → LLVM → Windows x64 EXE`，支持 Copy struct、唯一 class、拥有型 struct、混合内嵌字段、一维拥有数组、Span/ReadOnlySpan 借用视图及内建 List<T> 逐项构造集合、IntoArray 消费转换、IntoIter/foreach 消费迭代、集合借用视图及普通/ref/ref readonly 借用遍历，元素包括标量、Copy struct、唯一 class 和拥有型 struct。源码整体移动检查、按值参数消费、拥有返回、in/ref 函数借用、out 初始化参数与 Try 工厂、Option/Result 活动分支值、int/byte/bool 与 Option/Result 的穷尽 switch 表达式、负载模式、静态来源 ref/ref readonly 局部、多输入/固定字段候选的借用返回、条件 ref 表达式、正常退出递归 drop 与独立资源轨迹已接通；完整借用语言与安全评审尚未完成。

动态追加晚期 LLVM pass 消融已接纳两步删减：移除 sccp 与末尾 simplifycfg，shared dynamic 总体 Candidate/Current 为 0.954852，家族校正上界 0.990330；independent 为 0.991247、区间跨一。全部 32 项没有确认回退，十五个诊断模块与真实编译器的 COFF/IR 对照通过，三套实际 DLL 字节不变。完整 5,619 项、127 专项、26 示例、5,032 输出、46,080 保护页案例、116 堆观察及普通/-O 各 49 项证据破坏检查通过。仅为 LLVM.EmitObject 后端局部成本结果，不代表 Rust 编译速度或完整构建已达标；Rust 仍是运行性能、内存与代码生成主对照。见 benchmarks/codegen/2026-12-25-reduced-append-passes.md。

函数级 LLVM 管线入口候选已拒绝：共享/独立热点动态组相对当前版总体比为 1.002466/0.995032，区间均跨一，未证明减少成本；共享 dynamic-8 单项确认慢约 0.94%。相对禁用晚期管线，共享/独立动态组仍增加约 1.61%/5.23%。26 个 EXE、三套 DLL、两类输入的优化后 IR 与 COFF 均与当前版逐字节相同。实验通过 5,619 项完整测试、127 专项、26 示例、5,032 个边界输出、46,080 个保护页案例及 116 份堆观察；42 个正式计时进程的全部样本和 42 个含 Gen2 的 GC 样本均保留。普通/-O 各 49 类破坏检查、精确 bootstrap 与正 GC 保留检查通过。生产源码已按父提交原始字节恢复，重新构建后 127 专项及 26 示例通过。未新增运行时计时、进程内存或完整构建达标结论。见 benchmarks/codegen/2026-12-25-function-passes.md。

共享 noinline 短复制候选已拒绝：固定 32 项 DLL 与当前版逐字节相同；动态 40 项相对当前版总体耗时增加约 3.00%，27 项明确回退，4,096 次/3 B、9 B 分别慢约 4.40%/1.75%；逐次变化八项总体增加约 2.41%，三项明确回退。动态 Candidate/Rust 总体为 0.860952，但 38 项非空描述性比值为 1.022326，不能以空后缀收益掩盖差距。实验通过 5,621 项完整测试、129 专项、26 示例、5,032 个边界输出、92,160 个保护页案例、116 份堆观察及 11,390,400 个计时输出；普通/-O 各 62 类破坏检查与正 GC 保留检查通过。生产源码按父提交原始字节恢复，重新构建后 127 专项及 26 示例通过。失败探针和七个宿主 Gen0 样本完整保留，无新增进程内存或构建速度结论。见 benchmarks/codegen/2026-12-25-outlined-copy.md。

动态追加复制提供者归因已完成：复用冻结的 Sharpest/Rust DLL，只在诊断进程替换 Rust memcpy 的 IAT 指针，Rust 的 4,096 次/3 B、9 B 任务分别慢约 4.61%/1.62%；与同一提供者下的 Sharpest 比较区间均跨一，仍不能证明等效。原 Sharpest/Rust 的 3 B 任务确认慢约 4.13%，同提供者控制另有九项明确差距，全部保留。三方 1,800 个边界输出、74,304 个保护页案例、240 份堆观察与 856,800 个计时输出通过；三组比较共 123 项声明统一校正，普通/-O 各 47 类破坏检查及正 GC 保留检查通过。生产编译器未改，不新增进程内存或构建速度达标结论。见 benchmarks/codegen/2026-12-25-copy-provider.md。

新增逐次变化 UTF-8 片段拼装与 LLVM 后端成本证据：四方 O0/O2 的 1,344 个边界输出、128 份堆观察和 228,480 个计时输出通过，八项 Current/Rust 总体耗时比 0.991242、校正上界 1.028563，尚未证明总体更快；Current/NoLate DLL 相同。带一个共享追加热点的 1/8/32 包装器模块，其默认晚期处理后端总体增加约 2.24%（下界 1.007742）；无标记标量模块未检出明确变化，不外推完整构建或 Rust 编译速度。最终/首批普通及 -O 各 45/44 类破坏检查通过，所有失败准备、范围误判和原始批次分开保留。编译器源码未改，复用上一轮 5,619 项/26 示例回归；无新进程内存结论，既有 3/9 B Rust 差距继续保留。见 benchmarks/codegen/2026-12-25-varying-append.md。

按函数限定的动态追加修正已接纳为局部改进：固定 32 项套件整个 DLL 与 Current 逐字节相同；动态 40 项相对 Current 总体耗时比 0.814936，26 项确认改善、14 项未判定，未检出明确回退。两套相对 Rust 总体为 0.883804/0.839244，但后者主要受零长度收益影响，38 项非空的描述性比值为 0.997591；4,096 次/3 B 与 9 B 后缀仍分别慢于 Rust 约 4.79%/2.54%，相对短复制前版仍有五项差距，全部保留。完整 5,619 项测试、26 示例、127 专项、14,958,720 个计时输出及普通/-O 各 43 类破坏检查通过。动态 DLL 减少 512 B；本轮没有新的进程内存或编译速度结论，完整语言目标未完成。见 benchmarks/codegen/2026-12-25-scoped-append.md。

RFC 0028 实现轮新增 Option/Result 状态与 Value/Error 负载模式，支持拥有捕获在 guard 中只读观察、成功后转移和失败后重试。完整 4,894 项测试和 23 个原生示例通过；51 个共用程序覆盖 C#/HIR/native O0/O2，另有 42 项负例和四项 panic 检查。十六条新增手写资源轨迹在四种组合验证；四个 Rust 主对照内核的 1,560 个边界输出正确，既有 switch 的 1,560 输出和全部 987 B .text 不变。该实现轮没有新增计时或进程内存结论，语义见 `docs/rfcs/0028-variant-payload-patterns.md`，证据见 `benchmarks/codegen/2026-12-24-variant-patterns.md`。

随后对上述同一对冻结 DLL 完成独立成本补证：14 个计时进程逐项核验 5,255,460 个输出，八案例 Sharpest/Rust 几何耗时比 0.751076，校正单侧上界 0.757069。guarded 短/长循环比值为 0.331246/0.321561；真实分配 retained 为 1.008504/1.005211，两侧尚无明确速度差。728 次原产物堆观察中，长 retained 每次双方均分配并释放 491,520 块、累计请求 5,111,808 B、峰值活跃请求 120 B；21 个独立进程的 84 个内存工作输出正确。编译器未修改，沿用 4,894 项完整回归；没有完整内存优越性或语言验收结论。报告及复核入口见 `benchmarks/codegen/2026-12-24-variant-pattern-costs.md`。

新增 byte 标量和紧凑字节缓冲区基础，支持整数提升/转换、byte 数组/视图/List、精确引用及 byte 负载模式。完整 5,116 项测试和 24 个原生示例通过；Rust 字节校验、ASCII 十进制扫描的 200 个输出与 12 份真实堆观察通过独立复核。双方 byte/u8 步长均为 1 B，Option<byte>/Option<u8> 均为 2 B；本轮没有计时或完整内存达标结论，E06 文本迁移仍未完成。见 `docs/rfcs/0029-byte-values.md` 和 `benchmarks/codegen/2026-12-24-bytes.md`。

RFC 0030 新增可复用的 `.sp` UTF-8 文本库，提供严格验证、标量计数和逐个解码。完整 5,192 项测试和 25 个原生示例通过，含 76 项新增专项；实际 C#、原生 O0/O2 各核验全部合法标量及短字节串等 3,108,854 次结果，Rust 标准库主对照与独立 Python 复核通过，保存 60 份实际堆观察。包含 ASCII、中文和混合 Unicode 的编码 payload 对比；没有计时或完整内存验收结论，拥有型 string 与 E06 迁移仍待完成。见 `lib/README.md`、`docs/rfcs/0030-utf8-validation.md` 和 `benchmarks/codegen/2026-12-24-utf8.md`。

RFC 0031 已接通不可变 UTF-8 string：静态字面量、移动语义、ByteLength/RuneCount、只读 AsBytes、内容比较与消费 byte[] 的 FromUtf8。动态构造验证后接管缓冲区，失败返回字节错误位置并释放输入；Length、整数索引和隐式文本遍历给出迁移诊断。完整 5,323 项测试和 26 个原生示例通过，Rust 主对照每侧复核 1,554,522 项输出，保存 70 份真实堆观察；插值、拼接、Utf16String 与完整 E06 继续建设。契约见 `docs/rfcs/0031-utf8-strings.md`，证据见 `benchmarks/codegen/2026-12-24-strings.md`。

字符串分块优化已完成首批 Rust 时序对照：完整 5,335 项测试及 26 个原生示例通过。21 个独立计时进程核对 11,702,880 个输出，三方各 11,996 个边界输出正确；十八项当前/旧版耗时几何均值 0.5983，当前/Rust 仍为 1.2879，长比较约 2.04 倍，Rust 探索门槛未通过。ASCII 前缀与八字节比较保持原公共语义和分配行为；完整性能/内存验收仍未完成。证据与限制见 benchmarks/codegen/2026-12-24-string-costs.md。

原生内存辅助函数链接已补齐：合法 .sp 填充循环产生的 memset 现可在 EXE/DLL 中链接；同版 libcmt.lib 与相邻 libvcruntime.lib 按需提供支持。完整 5,343 项测试、26 个原生示例通过；Rust O0/O2 主对照共核验 116,280 项结果、12 次 null/零长度调用与 72 份实际堆观察。26 个旧 EXE 和两份字符串 DLL 的 .text/导入表不变。28 项证据破坏检查在 Python 普通及 -O 下拒绝；静态辅助函数保持 SSE2 默认分派，本轮没有计时或完整内存验收。见 docs/rfcs/0032-native-memory-primitives.md 和 benchmarks/codegen/2026-12-24-memory-primitives.md。

十六字节字符串分块通过本批 Rust 探索门槛：完整 5,345 项测试和 26 个原生示例通过；21 个独立计时进程核验 11,702,880 个输出。十八项当前/Rust 耗时几何均值 1.0824、校正上界 1.0959；当前/父版为 0.8410，未检出显著回退。长构造比较对 Rust 仍为 1.1119–1.1688，长中文扫描仍为 1.4061，保留逐案例未达标结论；整体语言和内存尚未验收。安全 .sp 算法保持原错误位置、句柄和分配行为，证据见 benchmarks/codegen/2026-12-24-string-packed.md。

UTF-8 整段验证改为按编码宽度直接检查：完整 5,381 项测试和 26 个原生示例通过；21 个独立计时进程核验 11,702,880 个输出。十八项当前/Rust 耗时几何均值 1.0375、校正上界 1.0576，当前/父版为 0.9485，未检出显著回退。保持原 API、错误位置、16 B 字符串句柄与分配行为，所选套件探索门槛通过，整体语言和内存尚未验收。证据见 benchmarks/codegen/2026-12-24-utf8-sequences.md。

字符串相等比较增加 64 字节块：完整 5,383 项测试和 26 个原生示例通过，259 项专项另行通过。既定十八项任务、21 个独立计时进程核验 11,702,880 个输出；当前/Rust 耗时几何均值 0.9903、校正上界 1.0096，当前/父版 0.9684、校正上界 0.9927，未检出显著回退。长相等/尾部不等任务较父版耗时下降约 14%，helper 由 179 B 增至 344 B。逐案例及完整语言/内存验收未完成；见 benchmarks/codegen/2026-12-24-string-compare64.md。

二元 UTF-8 字符串拼接已接通：借用两侧、按顺序求值，检查总长度后一次未初始化分配并复制，无重复校验；双空输入零分配，支持 a=a+b 覆盖。完整 5,475 项测试和 26 个原生示例通过，96 项拼接/资源专项此前单独通过。Rust 主对照的 4,512 个输出、128 份实际堆观察及 17 种普通/-O 证据破坏检查通过；25 个其他示例的 .text 和导入库列表不变。字面量折叠、连接链融合、+=、计时和完整内存验收待后续；见 benchmarks/codegen/2026-12-24-string-concat.md。

字符串容量复用追加已接通：string += string 左位置只求值一次、右侧借用，支持自身追加和搬迁修正，空后缀零分配，长度先检查上限；动态缓冲区可原地追加或 realloc，不重复 UTF-8 校验。完整 5,594 项测试和 26 个原生示例通过，120 项追加专项此前单独通过；十条资源轨迹在 O0/O2、正常/强制搬迁四种组合检查。Rust push_str/extend_from_within 主对照的 3,496 个输出、128 份实际堆观察及 18 种普通/-O 证据破坏检查通过；25 个其他示例的 .text 和导入库列表不变。无新增计时或完整内存验收结论；见 benchmarks/codegen/2026-12-24-string-append.md。

字符串追加成本补证完成：同一冻结 Sharpest/Rust DLL 的首批 14 个计时进程核验 6,908,160 个输出，32 项耗时几何均值 0.949188、校正上界 0.970010；完整工具重放另核验相同数量，总体 0.946850、上界 0.976149，两批分开保留。长二元连接的中文/emoji/组合文本两批均慢于 Rust，逐案例门槛未全部通过；ASCII 跨批波动。每批另有 21 个独立内存进程及两份原生堆观察，百万次 emoji 追加双方峰值请求同为 4,194,304 B。25 种普通/-O 破坏检查及 823,543 个有序 bootstrap 重采样复核通过。编译器未改，沿用 5,594 项完整回归；无完整语言或内存优越性结论。见 benchmarks/codegen/2026-12-24-string-append-costs.md。

CRT CPU 分派诊断完成：原始 Sharpest、同一诊断 DLL 的默认/检测后状态和 Rust 四方各七个独立计时进程，主批核验 13,816,320 个输出。检测后/默认的长连接中文、emoji、组合文本耗时比为 0.8805/0.8496/0.8300，对 Rust 为 1.0061/1.0072/0.9897，后者区间均跨一；原始产物的慢案例保留。3,496 项字符串与 112,640 项 O0/O2 保护页/整缓冲区检查通过，34 类普通/-O 证据破坏与精确 bootstrap 复核通过。六次宿主 Gen0 回收和短任务小回退完整报告；生产编译器及初始化未改，无新内存或完整语言验收结论。见 benchmarks/codegen/2026-12-24-cpu-dispatch.md。

按需 CPU 初始化已接入生产 EXE/DLL：只对最终 COFF 的实际 memcpy/memmove/memset 外部引用生成启动对象，首次用户执行前调用 MSVC 检测器；标量产物不增加启动代码。完整 5,612 项测试和 26 个原生示例通过，26 项专项另行通过。生产批 32 项 Rust 主对照核验 10,362,240 个计时输出，总体耗时比 0.952895、校正上界 0.955756；长连接相对上一版耗时下降约 17%–21%，同时保留 16 项普通/动态追加约 2%–9% 的回退。同一生产布局干预再次重复这些回退，说明不能将它们归到初始化后的分派状态；精确布局根因仍待隔离。启动与体积成本单列，未新增目标进程内存结论，完整语言验收继续进行。见 benchmarks/codegen/2026-12-24-cpu-startup.md。

CRT 代码位置隔离完成：保持同一生产程序/启动对象、CPU 策略与四个热点机器码（除复制调用位移），分别移动运行库代码 16/32/48 B；六方各七个计时进程，10,488 个边界与 20,724,480 个计时输出通过独立核验。Pad48/Current 的十六项普通/动态追加均值为 0.9172–0.9740，其中十四项确认改善，两项区间仍宽；对旧版十六项均未检出明确回退，但不证明零回退。Pad16 保留四项中文追加回退，Pad32 大多接近当前版；全部不利结果保留。28 类普通/-O 破坏检查与精确 bootstrap 复核通过。诊断填充没有进入生产，下一步评估通用短复制；无新进程内存或完整语言验收结论。见 benchmarks/codegen/2026-12-24-code-layout.md。

字符串追加 0–16 B 短复制已接入生产，短复制与外层追加均内联；较大复制继续走原路径。完整 5,616 项测试、26 个原生示例及 124 项专项通过。五方各七个独立计时进程核验 17,270,400 个输出，32 项当前/Rust 耗时几何均值为 0.884792、校正上界 0.892952，相对上一生产版为 0.920005；十六项普通/动态追加对 Rust、上一生产版和 Pad48 均确认改善。对 Rust 仍有十项区间跨一，长 ASCII 二元连接区间较宽；相对初始化前旧版，一项短自身追加慢约 0.37%。DLL 增加 512 B，代码与运行库布局也变化，不能将全部收益归因于短复制。首次未强制外层内联的候选明确回退，完整数据单独保留；两批各通过 28 类普通/-O 破坏检查及精确 bootstrap 复核。无新进程内存、启动或构建速度结论，完整语言验收仍在进行。见 benchmarks/codegen/2026-12-24-small-copy.md。

字符串追加动态回退修正实验完成，三个候选均拒绝，生产编译器保持原版。每批均通过 5,616 项测试、26 个原生示例及 124 项专项；固定 32 项和动态长度 40 项分别以 Rust 为主对照，逐批核验 14,958,720 个计时输出。第三候选移出空后缀与固定宽度条件，两套 Candidate/Rust 总体耗时比为 0.872432/0.837211，但相对当前生产版仍有五项固定片段、两项动态长度明确回退，最坏固定 dynamic_append 慢约 16.1%，因此撤回。固定 DLL 增加 512 B，进程内存与编译耗时未重测；三批普通/-O 各 43 类破坏检查通过，全部不利结果和宿主 GC 记录保留。生产源码已核对恢复并重新构建，当前动态回退仍待修正。见 benchmarks/codegen/2026-12-24-bounded-copy.md。

动态后缀长度与独立原生进程内存补证完成：三方 O0/O2 共 3,600 个边界输出、252 份堆观察、105 个原生 EXE 输出及 856,800 个计时输出通过独立核验。四十项当前/Rust 总体耗时比为 1.025155、校正上界 1.029847；相对短复制前生产版为 1.009592，有 23 项明确回退，一字节后缀/4,096 次追加慢约 14.81%。上轮固定片段的收益保留原始范围，一般动态长度的优化验收未通过。三方逻辑请求/释放一致，四个大任务的逻辑峰值约 64–68 MiB，原生进程系统峰值私有提交约 98–104 MiB；采样最大值与系统峰值分开报告。五个常量长度 Current/Previous EXE 逐字节相同，不据此推断所有动态程序的体积/占用无代价。普通/-O 各 32 类破坏检查通过；编译器未改，复用而非重跑 5,616 项/26 示例回归。下一轮优先修正动态长度循环回退，两个固定套件均保留为约束。见 benchmarks/codegen/2026-12-24-append-lengths.md。

## 构建与验证

当前固定 .NET SDK **10.0.302**、Roslyn **4.14.0** 和 LLVM **20.1.2**。目标程序不需要 .NET；编译器宿主目前需要 .NET。原生链接需要 MSVC x64 构建工具与 Windows 10/11 SDK。

```powershell
dotnet restore Sharpest.sln --locked-mode
dotnet build Sharpest.sln
dotnet test Sharpest.sln --no-restore

# 完整验证：发布配置测试、PE 检查和原生示例
.\eng\verify.ps1
```

链接器与 SDK 默认自动发现；自定义安装可设置 `SHARPEST_LINKER` 为 x64 `link.exe` 完整路径，`SHARPEST_KERNEL32_LIB` 为 x64 `kernel32.lib` 完整路径。链接还需要同版 MSVC x64 `libcmt.lib` 和同目录 `libvcruntime.lib`，默认从链接器目录推导，也可用 `SHARPEST_NATIVE_RUNTIME_LIB` 指定其中的 libcmt.lib。缺少相邻内存库时在创建输出前失败。链接器按需取出大栈帧 `__chkstk`、`memset/memcpy/memmove` 等实际引用的辅助代码；本轮产物不引入 CRT 启动或运行库 DLL，当前内存函数保留 SSE2 默认分派。验证范围见 `docs/rfcs/0025-windows-stack-probes.md` 和 `docs/rfcs/0032-native-memory-primitives.md`。编译器通过 NuGet 原生依赖加载固定版本的 LLVM，不要求安装 Clang，也不会调用 rustc 编译 Sharpest 程序。

## 使用原型

```powershell
# 检查语法、类型、控制流和确定赋值
dotnet run --project src/Sharpest.Cli -- check examples/arithmetic/Program.sp

# 独立 HIR 参考执行器，输出 55
dotnet run --project src/Sharpest.Cli -- interpret examples/arithmetic/Program.sp

# 生成原生 EXE、输入 .ll、代码生成前 .codegen.ll 和 COFF 对象文件
dotnet run --project src/Sharpest.Cli -- build examples/arithmetic/Program.sp --profile release -o artifacts/arithmetic.exe
& .\artifacts\arithmetic.exe
$LASTEXITCODE # 55

# 这个例子成功时退出码为 0
dotnet run --project src/Sharpest.Cli -- run examples/control-flow/Program.sp --profile release

# 查看实际 LLVM IR
dotnet run --project src/Sharpest.Cli -- emit-llvm examples/arithmetic/Program.sp

# 查看结构体大小、对齐与字段偏移，并运行嵌套结构体复制示例
dotnet run --project src/Sharpest.Cli -- layout examples/structs/Program.sp
dotnet run --project src/Sharpest.Cli -- run examples/structs/Program.sp --profile release

# 唯一对象：按值传参移动、返回和作用域清理
dotnet run --project src/Sharpest.Cli -- run examples/owned-objects/Program.sp --profile release

# 函数借用：in 读取、ref 替换调用者对象、借用结束后消费
dotnet run --project src/Sharpest.Cli -- run examples/borrowed-objects/Program.sp --profile release

# 拥有字段：借用并替换子对象、移动父对象、递归释放
dotnet run --project src/Sharpest.Cli -- run examples/owned-fields/Program.sp --profile release

# 拥有型 struct：内嵌拥有字段、整体移动、ref 替换和返回旧值
dotnet run --project src/Sharpest.Cli -- run examples/owned-structs/Program.sp --profile release

# 字段移出和部分初始化：提取子对象、保留兄弟字段、恢复完整值
dotnet run --project src/Sharpest.Cli -- run examples/partial-owned-fields/Program.sp --profile release

# ref 两阶段借用：保留位置，读取旧值，再进入独占调用
dotnet run --project src/Sharpest.Cli -- run examples/two-phase-borrows/Program.sp --profile release

# 字段赋值：兄弟字段移动、自赋值和嵌套 payload 写入
dotnet run --project src/Sharpest.Cli -- run examples/field-assignments/Program.sp --profile release

# 拥有字段赋值结果：链式移动、读取和隐式 in 借用
dotnet run --project src/Sharpest.Cli -- run examples/assignment-expressions/Program.sp --profile release

# ref 局部：真实位置别名、字段重借用与最后使用后的权限恢复
dotnet run --project src/Sharpest.Cli -- run examples/ref-locals/Program.sp --profile release

# 数组：连续 Point 缓冲区、元素 ref、拥有字段和正常清理
dotnet run --project src/Sharpest.Cli -- run examples/arrays/Program.sp --profile release

# Span：可写填充、只读切片返回及求和
dotnet run --project src/Sharpest.Cli -- run examples/spans/Program.sp --profile release

# 拥有元素：内嵌 struct 数组、元素替换和递归清理
dotnet run --project src/Sharpest.Cli -- run examples/owned-arrays/Program.sp --profile release

# 集合：运行时逐项构造、拥有元素扩容及提前返回清理
dotnet run --project src/Sharpest.Cli -- run examples/lists/Program.sp --profile release

# Option / Result：成功返回拥有集合，失败释放已构造前缀
dotnet run --project src/Sharpest.Cli -- run examples/variants/Program.sp --profile release

# 标量模式、守卫和拥有结果转移
dotnet run --project src/Sharpest.Cli -- run examples/switch-expressions/Program.sp --profile release
dotnet run --project src/Sharpest.Cli -- run examples/variant-patterns/Program.sp --profile release

# out 初始化与 Try 工厂：成功返回拥有集合，失败清理已构造前缀
dotnet run --project src/Sharpest.Cli -- run examples/out-parameters/Program.sp --profile release

# 显式消费集合，复用或缩容缓冲区得到拥有数组
dotnet run --project src/Sharpest.Cli -- run examples/into-array/Program.sp --profile release

# 集合借用遍历：保留原集合，显式 ref 修改元素
dotnet run --project src/Sharpest.Cli -- run examples/borrowed-iteration/Program.sp --profile release

# 消费迭代：逐项转交拥有元素，提前返回时清理剩余后缀
dotnet run --project src/Sharpest.Cli -- run examples/iteration/Program.sp --profile release

# 生成可从 .NET 或其他 C ABI 调用方加载的原生 DLL；库编译不要求 Main
dotnet run --project src/Sharpest.Cli -- build-library benchmarks/steady-state/Kernels.sp --export integer=Sharpest.Benchmarks.Kernels.Integer --profile release -o artifacts/kernels.dll
```

目前没有控制台字符串标准库，示例通过 `Main` 的进程退出码报告计算结果；`interpret` 则打印结果并成功退出。`build` 默认开发态，`--profile release` 启用 LLVM O2。两者使用相同的前端规则。

## 当前语言范围

支持多个源文件、普通命名空间、作为函数容器的类、静态方法、`int/bool/void`、局部变量、递归、值参数、表达式体方法、整数/布尔运算、赋值、前后缀增减、条件表达式、短路、`if/while/for`、`break/continue/return`。

支持具名 Copy struct、嵌套字段、值参数/返回、`new S()`/对象初始值设定项、上下文 `new()`、`default(S)`/上下文 `default`、字段读写与增减。按字段检查确定初始化，未完整初始化的聚合不能整体读取。布局按声明顺序和 Windows x64 对齐计算，每次原生发射在优化前与 LLVM 的实际大小、对齐和字段偏移核对。空结构体物理大小为 1 字节，但不增加确定初始化义务。

源码作用域已保留到控制流：正常离块、提前返回和循环跳转按声明逆序结束局部存储，后端发射 LLVM lifetime 标记；for 初始化变量保留到循环退出。当前唯一 class 子集在这些边界递归释放仍拥有的对象，完整表达式清理拥有临时值；实际必要分配采用 Windows 原生堆，不引入 CLR 对象头。移动后的源位置、重复消费、分支也许移动和循环重复移动均检查。字段赋值先选择目标位置，在 RHS 期间仅保留寻址经过的祖先 class 句柄；允许兄弟移动、拥有字段自赋值和安全的 payload 写入，仍禁止使目标地址失效。内嵌 struct 槽位不因其中的值移出而失效。规则和范围见 `docs/rfcs/0003-storage-lifetimes.md`、`0004-unique-objects.md`、`0010-field-assignment-addresses.md`。

拥有赋值表达式的结果被另一拥有上下文使用时会继续移动，因此 `a=b=new Node()` 最终只有 a 拥有对象，这是明确的 C# 语义迁移差异。字段接收者 `(a=Make()).Value` 则保留 a。new 表示逻辑对象，发布优化允许消除不必要的物理分配；不能用源码 new 次数推断实际堆分配数。当前没有用户析构/Dispose 钩子，panic 不展开栈。

in/ref 支持标量、Copy struct、拥有型 struct 和当前唯一 class 子集，借用保持到调用结束；不相交字段可分别借用。in 冻结位置和负载，不能修改或移出拥有值；ref 可以替换调用者拥有值，暂时移出后须在每条正常返回路径恢复。调用点可省略 in 并借用临时值，ref 必须显式且要求位置。ref 实参支持两阶段借用，`Replace(ref n,n.Value+1)` 与 `Replace(ref n,Read(in n)+1)` 可直接编译；求其他实参期间仍禁止重叠写入和移动，同一调用的 ref/ref 或 ref/in 不得重叠。内部 in class 直接传 payload，ref class 传句柄位置，struct 借用传聚合地址；规格见 `docs/rfcs/0005-borrowed-parameters.md`、`0007-owned-structs.md`、`0009-two-phase-ref-arguments.md`。

out 已支持已有局部、字段、ref 位置及数组/List/可写视图元素，类型覆盖当前标量、Copy/拥有 struct、唯一 class、数组、List 和拥有迭代器。所有正常返回路径（包括 false）必须初始化完整输出；实参先从左到右求值，随后释放旧拥有值并进入被调用方。两阶段独占检查允许已有值快照，阻止地址失效和重叠输出；out 修改使旧整数区间事实失效。当前仍需事先声明位置，out var、out T name、丢弃位置和视图句柄输出尚未开放；可恢复 OOM 仍待实现。Option/Result 值另见 RFC 0023；out 契约见 `docs/rfcs/0022-output-parameters.md`。

内建 `Option<T>` / `Result<T,E>` 已支持 Some/None、Ok/Err、IsSome/IsNone/IsOk/IsErr 和消费式 Unwrap/UnwrapErr，可存入字段、数组/List，传参/返回及 in/ref/out。只有全部可能负载均 Copy 时才可隐式复制；拥有失败值整体移动，正常清理只释放活动分支。default Option 为 None，Result 必须显式选择分支，错误解包 panic 70。Option/Result 已复用 bool、唯一 class 及结构体/嵌套分支中可证明无效的编码，不增加包装堆对象；不能安全容纳另一分支时保留显式标签。Option<bool> 为 1 B，Option<Owner> 与 Result<Owner,Node> 为 16 B，十四组探针大小/对齐与本批 Rust 相同。非零 None 的局部、字段和数组默认值另行初始化，移动后的物理清空仍须可安全 drop。当前已支持 int/bool 模式及 RFC 0028 的 Option/Result 状态与直接负载模式；借用负载 API、自动错误传播或通用最优布局保证仍未实现。语义见 `docs/rfcs/0023-variant-values.md`，表示与验证边界见 `docs/rfcs/0024-niche-layouts.md`。

`ref T alias=ref source` 和 `ref readonly T alias=ref source` 支持局部、参数及其字段的静态来源，也支持单变量 ref var 推断。别名绑定原位置，按 CFG 最后使用结束借用，并跟踪父子来源与字段冲突；不增加运行时 alias 槽或资源拥有者。可以从 ref 局部再借用不相交字段，readonly 子树不能修改或移出。RFC 0013 后续开放单一 in/ref 输入的固定路径借用返回；结果可继续绑定局部、访问字段或作为 in/ref 实参，返回真实指针并保持来源保护。局部/临时地址逃逸、多输入与动态返回路径仍拒绝。见 `docs/rfcs/0012-ref-locals.md`、`0013-borrow-returns.md`。

可执行程序的 `Main` 必须唯一、无参数，返回 int 或 void；库编译不要求入口。当前 DLL 导出采用 Windows x64 C ABI，导出方法须可访问、参数限按值 int、返回值限 int/void；导出名须是唯一的 ASCII 标识符。借用、bool 和 struct 的外部 ABI 尚未开放，不能把内部调用布局视为稳定互操作契约。

支持显式 unchecked 块/表达式；整数加减乘回绕，移位计数屏蔽为低 5 位。除零与最小负整数除以/取余 `-1` 进入 panic，原生进程以 70 退出。该退出码是原型约定，尚无带源码位置的完整 panic 运行库。余数指令选择可使用保守 CFG 区间分析，只有证明非负且除数为正整数常量时才使用无符号余数；不确定和可能回绕时保留原有语义，细节见 `docs/rfcs/0002-integer-range-analysis.md`。

class 可以直接拥有 class 字段，new 必须填齐没有默认值的字段（SHP3007）。支持嵌套字段访问、字段替换、in/ref 子对象借用和按字段声明顺序递归释放；赋值先选择目标，再求 RHS、释放目标当前旧值，最后移入新值。拥有字段按值使用会移出，未受影响的兄弟字段仍可使用；部分值离开作用域只释放剩余字段。拥有字段赋值也可以作为表达式：`Leaf r=box.Child=MakeLeaf(7)` 将结果移出到 r，目标 Child 随后须恢复；字段读取及隐式 in 借用结果保持目标有效。详见 `docs/rfcs/0006-owned-class-fields.md`、`0008-field-moves-and-partial-initialization.md`、`0011-owned-assignment-results.md`。

拥有型 struct 已支持完整构造、整体/字段移动、覆盖、参数/返回、字段替换和 in/ref 借用，并可内嵌在 struct/class 中，自身不增加堆对象。局部 struct 可逐字段初始化或在移出后恢复；整体读取前须完整有效，class 不能靠字段赋值隐式分配。它不提供 C# 含引用 struct 的隐式浅复制；new 必须填齐没有默认值的拥有字段，default 拥有值仍拒绝。规格见 `docs/rfcs/0007-owned-structs.md`、`0008-field-moves-and-partial-initialization.md`。

运行时长度的一维 T[] 支持 int、bool 和可默认初始化的 Copy struct 元素；包括构造/初始化列表、Length、索引、字段存储、移动/覆盖、参数/返回及 in/ref。句柄为 16 B，int/Point 元素步长为 4/8 B，空数组不分配。元素 ref 绑定已求值的真实位置，借用权限保守覆盖整个数组，活跃时阻止来源替换、移动和冲突写入。默认检查负长度与越界，原生 panic 退出 70；见 `docs/rfcs/0014-owned-arrays.md`。

Span/ReadOnlySpan 已支持数组转换、构造、AsSpan、Slice、Length、索引、元素 ref/ref readonly、按值参数再借用和单一输入固定拥有字段来源的视图返回。可写视图的句柄复制建立独占再借用，父权限在子视图最后使用后恢复；只读视图可共享复制。视图不拥有缓冲区，不增加分配或运行时借用表。来源在声明处固定，普通字段不能存视图；尚不支持句柄重新赋值、default、ref/in/out 视图句柄、ref struct、stackalloc 或区间不相交证明，见 `docs/rfcs/0015-borrowed-spans.md`。

数组与视图另已支持唯一 class 和含拥有字段的 struct 元素；非空拥有元素数组须提供完整初始化列表，空数组可用常量零长度。正常清理按下标递增递归释放元素，再释放缓冲区。直接/间接按值移出非 Copy 元素或拥有字段会报错，可通过正常返回前恢复有效值的 ref 函数替换并返回旧值。不从输入返回借用的内部 in T[] 调用直接传数据指针和长度，返回根句柄借用的调用仍保留稳定位置。List 到数组的显式消费转换见 RFC 0018，数组运行时逐项构造工厂与可恢复 OOM 仍待扩展，见 `docs/rfcs/0016-owned-array-elements.md`。

List<T> 已支持可选 int 容量构造、Add、Count/Capacity、索引、整体移动、拥有字段、参数/返回及 in/ref。句柄为 `{ ptr data, i32 count, i32 capacity }`，大小 16 B；容量与有效元素数分开，Add 消费拥有值，增长使用重分配保留有效前缀，正常提前返回只释放已加入元素。备用空间不清零，不增加集合包装对象。活跃元素引用阻止 Add，最后使用后可恢复权限；只读借用不能修改集合。IntoArray() 已支持显式消费集合得到拥有数组：满容量复用，空集合释放备用缓冲区，其他非空情况使用重分配保留有效前缀并调整到精确 Count 大小。RFC 0020 已接通 HeapReAlloc 的增长/缩容，可能原地调整或搬迁，不能据此推导 allocator 内部零复制。ToArray() 复制语义和集合初始化器仍待实现。这是内建泛型拼写，用户泛型尚未实现，见 `docs/rfcs/0017-initialized-prefix-lists.md`、`0018-consuming-list-to-array.md`。

数组/List 的 IntoIter() 已支持显式转交缓冲区，返回可存储、移动、传参/返回及拥有字段的 OwnedIterator<T>。foreach 消费迭代器并逐项取得拥有元素，游标在循环体前推进；正常离块、continue、break 和 return 均清理当前仍有的值，最终只清理剩余后缀并释放基地址。IntoIter 不新增分配、不缩容，迭代器当前 16 B。foreach 绑定只读，class 负载仍可修改，拥有值/字段可消费。消费迭代器仍不支持 ref 遍历；见 `docs/rfcs/0019-consuming-iteration.md`。

数组、List 和视图的普通 foreach 已支持借用遍历：Copy 元素按值复制，拥有元素隐式只读借用，不消费原集合。List 通过 CollectionsMarshal.AsSpan 取得 Count 有效前缀的可写视图；Span/ReadOnlySpan 支持 ref/ref readonly foreach，可写 ref 可修改/替换元素。临时拥有来源延长到循环退出，活跃遍历借用阻止扩容等失效操作。普通 class 迭代变量的负载在这里也只读，这是明确的 C# 语义兼容差异；修改请使用显式 ref 视图遍历。await/解构 foreach 和用户枚举器模式继续建设，见 `docs/rfcs/0021-borrowed-iteration.md`。

尚未实现多维/嵌套数组、用户构造析构及失败构造安全、scoped、内联 out 声明、多来源/动态路径借用返回及 ref 重新绑定、字符串插值/拼接及 UTF-16、用户泛型、接口、跨包构建、标准库、完整访问控制、异常、异步或 Linux 目标。不支持的语法给出错误，不静默改变内存语义。当前原生产物没有 GC/CLR；后续策略及运行依赖按设计第 13.7 节透明报告。

所有权检查位于 `src/Sharpest.Ownership`，覆盖根/字段移动状态、借用活跃性、分支与循环不动点和确定存在的借用；编译器通过 SourceOwnership 接入当前 class/struct/数组/集合子集。HIR 参考执行器另提供 InterpretWithResources，独立核对正常路径的对象图与资源事件。

## 对照实验

```powershell
# 需要 Rust 1.98.1；NativeAOT 修复版运行库会按项目声明还原
.\eng\baseline.ps1 -Samples 7

# PowerShell 7：预热后的 Sharpest / Rust 主对照；.NET 作为补充
pwsh -NoProfile -File eng/steady-state.ps1 -Processes 7

# 唯一 class / Rust Box：使用全新目录保存输出、布局、实际 DLL 反汇编及计时 smoke
pwsh -NoProfile -File eng/owned-objects.ps1 -OutputDirectory benchmarks/results/my-owned-run

# 逐项构造集合 / Rust Vec：保存实际 DLL、IR、反汇编和独立结果核验
pwsh -NoProfile -File eng/list-codegen.ps1 -OutputDirectory benchmarks/results/my-list-run
py eng/verify-list-codegen.py benchmarks/results/my-list-run

# 对新生成的对象结果目录做 7 进程采样；目录内的 process-sampling 必须尚不存在
pwsh -NoProfile -File eng/measure-owned-objects.ps1 -InputDirectory benchmarks/results/my-owned-run -Processes 7
```

三个实现计算相同的整数循环，原始数据保存在 `artifacts/baseline/results.json`。基线包含进程启动开销、不同优化器和未统一的构建缓存，属于 smoke 实验，不能用于声称达到方案中的性能/内存门槛。

稳态入口覆盖整数与 Copy struct 两项无分配内核，随机交错四种实现，每次计时结果都与独立 oracle 对照。报告首先列出 Sharpest/Rust 比率和几何均值，以独立进程重采样，对 Rust 全部案例与几何均值校正多重比较；.NET 单独列为补充家族。自动保存同次 Rust 构建的 IR/汇编、Sharpest 优化后 IR、实测 DLL 反汇编与双方布局探针。结果解释见 `benchmarks/README.md`，热点分析见 `benchmarks/codegen/2026-12-23-rust-primary.md`；完整速度与内存验收仍在进行。

新增拥有对象入口首先发现约 21.13 倍的 Sharpest/Rust 单进程差距：Rust 消除了堆分配，Sharpest 仍逐次分配释放。完善 allocator 契约后，双方均消除该负载分配，新批中位比约 0.6396；两个批次各 100 个输出正确且原始证据保留。它们都是单进程 smoke，不能作为实际分配吞吐、堆占用或完整性能门槛通过的证据。详见 `benchmarks/codegen/2026-12-23-owned-objects.md`。

同一入口新增 borrowed 递归负载，双方均保留每轮真实分配。直接检查 Rust 热点后，Sharpest in class 改为直接传 payload，消除句柄二次解引用。随后对同一 DLL 做 7 进程采样：中位数为 14.7875/13.8837 ms，比值 1.0651，仍比 Rust 慢约 6.5%；成对均值比 1.0635，校正单侧 bootstrap 上界约 1.0880。34 个借用正例、负例和原生资源轨迹覆盖契约，实际基准另核对小输入资源事件。三个探索 smoke 批次、多进程原始数据及机器码分析见 `benchmarks/codegen/2026-12-23-borrowed-objects.md`；独立内存报告仍未完成。

入口另加入 nested：class 直接拥有两个 class 字段，替换字段后递归只读访问，与 Rust Box 直接比较。两批各 100 个输出通过；正式优化产物双方每轮都保留 4 次分配、布局一致。初始化修复去掉两条空清理路径，Sharpest 的 nested 函数从 300 B 减至 263 B；最终单进程中位比为 0.9948，没有跨进程或显著提速结论。布局、实际 DLL 反汇编、payload 边界与独立证据核验见 `benchmarks/codegen/2026-12-23-recursive-owned-fields.md`。现有多进程脚本的统计家族仍只有 Owned/Borrowed，nested 尚未并入。

ref 实参两阶段借用另有直接 Rust 代码生成对照：`pwsh -NoProfile -File eng/two-phase-codegen.ps1`。标量、Copy struct、唯一 Node 三个循环与 Rust 比较，并用 Sharpest 显式快照版定位语法成本；315 个输出通过，两个 Sharpest DLL 的 .text 相同，双方三个热点均无实际堆分配。本轮没有计时或独立进程内存结论；报告见 `benchmarks/codegen/2026-12-24-two-phase-borrows.md`，独立核验入口为 `eng/verify-two-phase-codegen.py`。

此前字段赋值的 transfer_owned / Rust Box 对照见 `benchmarks/codegen/2026-12-24-field-assignments.md`。随后改为 `Leaf retained=current.Left=current.Right`，双方实际优化产物仍每轮两次 4 B 分配、无聚合存储；回归结束后单独运行的单进程 smoke 比值为 1.0084，同批六项共 600 个输出正确。该套件 Sharpest 的整个 .text 与上一轮相同，不能把耗时波动视作新收益。

拥有字段赋值另发现并修复堆内聚合存储阻碍分配消除的问题：`pwsh -NoProfile -File eng/assignment-expression-codegen.ps1` 直接与 Rust 比较。Sharpest 最初保留 40、4、4 B 分配点，改为非 Copy struct 逐字段存储后，该内核双方均消除实际分配与 alloca；修复前后各 117 个输出独立复核。失败批次、实际 DLL 反汇编和限制见 `benchmarks/codegen/2026-12-24-assignment-expressions.md`。该轮没有新增跨进程性能或完整内存达标结论；最新完整回归见下方拥有元素进展。

ref/ref readonly 局部已加入 Rust 主对照：`pwsh -NoProfile -File eng/ref-local-codegen.ps1`。整数、Copy struct 不相交字段、混合拥有对象字段三个内核共 210 个输出及 50 项源码/产物指纹独立核验。双方三个热点均无 alloca、load/store 或实际堆分配，仍有循环展开、寄存器分配和 Rust allocator shim 差异；没有新增计时或完整内存结论。实际 DLL、反汇编和限制见 `benchmarks/codegen/2026-12-24-ref-locals.md`。

借用返回继续直接与 Rust 对齐：`pwsh -NoProfile -File eng/borrow-return-codegen.ps1`。标量、Copy struct 字段 accessor 和混合拥有对象转发三个内核共 210 个输出、52 项指纹通过独立核验，双方优化热点都消除临时存储与实际堆分配。实际函数代码 Sharpest/Rust 分别为 100/104、176/303、175/194 B；循环展开不同，不能据此认定性能或应用内存达标。52 个新增共用语义案例通过 C#、HIR、native O0/O2，既有数值/结构体、对象和 ref 局部套件的 .text 与历史产物一致；报告见 `benchmarks/codegen/2026-12-24-borrow-returns.md`。

拥有数组新增 Rust Box<[int/Point]> 主对照：`eng/array-codegen.ps1` 与 `eng/verify-array-codegen.py` 核对 140 个输出、57 项指纹、真实分配与元素访存。完整回归为 **2,601 项及十三个原生示例通过**。回归结束后，`eng/measure-arrays.ps1` 单独运行七对独立进程，13,440 个计时输出通过独立核验；integers/points 的 Sharpest/Rust 成对耗时比为 0.9705/0.6556。本机固定长度探索不替代完整性能或进程内存验收，历史较慢项仍保留；布局、实际 DLL 反汇编和限制见 `benchmarks/codegen/2026-12-24-arrays.md`。

Span 继续直接对照 Rust `&[T]`/`&mut [T]`：`eng/span-codegen.ps1` 与 `eng/verify-span-codegen.py` 独立核对 140 个输出、57 项指纹。双方保留真实缓冲区和元素访存，均消除两个内核的切片/元素边界检查，视图没有额外分配；句柄均 16 B、align 8，但长度字段 ABI 不同。最新完整回归为 **2,823 项及十四个原生示例通过**；五套既有 Sharpest .text 与历史产物逐字节相同。本轮没有计时或进程内存结论，历史 Rust 差距仍保留；详见 `benchmarks/codegen/2026-12-24-spans.md`。

拥有元素数组直接对照 Rust `Box<[Box<Leaf>]>` / `Box<[Entry]>`：`eng/owned-array-codegen.ps1` 与 `eng/verify-owned-array-codegen.py` 核对 140 个输出、57 项指纹。对照发现并修复递归 in 数组句柄间接访问，Sharpest 两个导出中的 alloca 从各一个降为零，保留每轮五/六次真实分配；修复前后批次均保留。完整回归为 **3,007 项及十五个原生示例通过**；六套既有机器码逐字节不变。没有新增计时或进程内存结论；布局、实际 DLL 及未消除差异见 `benchmarks/codegen/2026-12-24-owned-arrays.md`。

集合缓冲区重分配已直接对照 Rust Vec：四组共 700 个输出独立核验，另以 21 个独立进程保存 40,320 个计时输出。65,536 个 int 的 grow/shrink 耗时比 Sharpest/Rust 为 0.8266/0.8359，相对旧 Sharpest 为 0.5493/0.7177；257 元素案例尚无明确提速证据。此为本机探索，不覆盖完整性能或进程内存验收。实现见 `docs/rfcs/0020-buffer-reallocation.md`，证据见 `benchmarks/codegen/2026-12-24-reallocation.md`。

借用遍历已直接对照 Rust 切片 iter/iter_mut，修正了编译器私有遍历索引的重复边界检查；修正前后各 210 输出和实际 DLL/IR/反汇编证据见 `benchmarks/codegen/2026-12-24-borrowed-iteration.md`。随后独立运行 21 个进程，逐项核验 5,244,120 个计时输出：257/65,536 个整数的 Sharpest/Rust 成对几何耗时比为 1.04817/1.07174，仍慢约 4.8%/7.2%；Point 视图负载为 0.78979/0.73161。没有确认先前向量化变化带来回退，五个新降级候选均未采用，编译器保持上一已验证实现。正式统计、失败候选与复核入口见 `benchmarks/codegen/2026-12-24-borrowed-iteration-costs.md`；本批没有新增进程内存或整体验收结论。

Option/Result 的 `eng/variant-codegen.ps1` 直接对照 Rust 同任务，`eng/verify-variant-codegen.py` 独立核对七个内核的 490 个输出、62 项源码/产物指纹及十四组真实布局，保存实际 DLL、优化 IR 和反汇编。RFC 0024 缩小了 bool/内嵌拥有值及适用 Result 的表示；随后 RFC 0026 调整大变体的内部返回存储，让 Point 字段循环恢复向量化。21 个独立进程的 2,787,120 个计时输出正确，短/长 fields 相对父版本耗时比为 0.24943/0.21445，对 Rust 为 1.01145/1.05400；长循环仍有明确差距，owned/recursive 尚无明确提速结论。完整 4,417 项 Release 测试及 21 个原生示例通过，十三套旧 .text 不变；报告及全部样本见 `benchmarks/codegen/2026-12-24-variant-returns.md`。静态布局与本机计时不等于完整内存或性能达标；早期批次继续保留。

Option/Result 的后续计时补证复用上述同一对正式 DLL，14 个独立进程逐项核对 6,988,800 个输出。niche/both/embedded 在短/长循环中的 Sharpest/Rust 耗时比为约 0.22–0.38：Sharpest 代码较大但已经向量化，Rust 仍有标量循环及实际指向 ret 的 allocator shim 调用，不能仅按热点体积认定性能缺陷。fields 新批次比值为 0.98618/0.99009，与上轮 1.01145/1.05400 一并保留，不宣称稳定胜出或新增编译器收益。本轮没有修改编译器或新增内存结论；全部样本和限制见 `benchmarks/codegen/2026-12-24-variant-costs.md`。

out/Try 工厂直接对照 Rust Option/Result：`eng/out-parameter-codegen.ps1` 和 `eng/verify-out-parameter-codegen.py` 核对 210 个输出、51 项源码/产物指纹及实际 DLL 反汇编。标量和 Copy struct 两侧均消除输出槽与临时访存；拥有集合仍保留真实分配和有效前缀清理。三个热点 Sharpest/Rust 为 491/492、567/584、760/782 B，不据此推导速度或完整内存胜出；完整验证为 3,979 项及二十个原生示例通过，十二套旧 .text 逐字节不变。本轮没有新增计时或进程内存测量，见 `benchmarks/codegen/2026-12-24-out-parameters.md`。

## 工程与下一阶段

| 路径 | 职责 |
| --- | --- |
| `src/Sharpest.Compiler` | 诊断、绑定、HIR、控制流与确定赋值、解释器、LLVM 与原生构建 |
| `src/Sharpest.Ownership` | 独立所有权 IR、静态分析和资源轨迹实验 |
| `src/Sharpest.Cli` | check、interpret、emit-llvm、layout、build、run、build-library |
| `tests/Sharpest.Compiler.Tests` | C# 实际执行差分、参考/原生对照、负例、PE 和所有权测试 |
| `examples` | 当前能编译运行的程序 |
| `benchmarks` | 首批对照工程 |
| `docs/进度.md` | 按设计门槛记录的完成状态与下一步 |
| `docs/rfcs` | 语义规格、范围与决策 |

下一阶段在已有拥有元素数组、Span/ReadOnlySpan、List 逐项构造与前缀清理、IntoArray 转换和 IntoIter/foreach 消费迭代基础上，已有扩容/缩容重分配路径，集合借用视图与借用 foreach 也已接通，已有 out/Try 初始化、Option/Result 与可证明的 niche 压缩，继续完善失败值协议、共享图和真实迁移模块；Windows 大栈帧 `__chkstk` 链接缺口已由 RFC 0025 补齐，大变体字段循环的向量化已接通，继续以实测判断 Rust 差距，保留 fields 跨批次波动，不为缩短代码强制降级已获益的向量循环；完善视图重新绑定、栈存储、来源契约、真实分配和独立内存报告。每轮完成并验证后进行 Git 提交；整个语言目标保持进行中，当前测试通过仅证明已覆盖的原型范围。
