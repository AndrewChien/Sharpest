# 序列扫描：双 Rust 基线与独立原生批量对照

Rust 是主对照。复用 `../sequence-loop-bounds/Kernels.sp` 与 `reference.rs` 的六个完整数组／Span 扫描，不修改旧源码。新增普通 `.sp` 批量方法，逐项调用旧内核并写入宿主 `Span<int>`；Rust 使用同样的循环。保留复用原 C 导出的版本，另构建普通内部函数版本：只将原六个导出头替换为 `#[inline] pub fn`，同一普通函数由 scalar 包装器和 batch 调用。`inline` 是允许优化的提示，没有使用 `inline(always)`；`read` 的 `inline(never)` 保持。准备时生成并逐字校验这个机械变换，不改算法、初始化、溢出或失败语义。保留原 scalar 导出，分别测量原生宿主逐次间接调用及一次进入批量函数两条路径。双方均允许正常内联、常量传播和分配优化；两条路径的差额包含这些因素，不能解释为纯 CLR 转换成本。

准备与验证（仓库根目录，Windows x64）：

```powershell
dotnet build src/Sharpest.Cli -c Release --no-restore
py -3 -X utf8 benchmarks/sequence-batches/test_protocol.py
py -3 -X utf8 -O benchmarks/sequence-batches/test_protocol.py
py -3 -X utf8 benchmarks/sequence-batches/study.py prepare src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll artifacts/round269/prepared-01
py -3 -X utf8 benchmarks/sequence-batches/study.py verify artifacts/round269/prepared-01
py -3 -X utf8 benchmarks/sequence-batches/timing.py run artifacts/round269/prepared-01 artifacts/round269/timing-01
py -3 -X utf8 benchmarks/sequence-batches/timing.py verify artifacts/round269/timing-01
```

目录必须新建。准备包冻结 CLI 完整输出、实现源码、原输入、所有宿主源码与依赖、命令及版本。Sharpest 与 Rust 编译单元显式使用 `x86-64` 及相同有效特性；Rust 保留同次构建的优化前后 bitcode、公开 IR、对象、汇编与实际 DLL。预编译 Rust 标准库不是这些特性检查覆盖的源码编译单元。

六个 O0/O2 库各验证 36 项 × `[0,1,7,64]` 次调用 × 两条路径的完整整数输出及两端各四个哨兵，使用固定 .NET 10.0.10 外部宿主观察目标模块自身 IAT 堆请求，另做真实 17B 分配／释放正控制。逐次非空调用要求每次一个数组；批量路径允许优化减少分配，但必须保留实际计数、请求尺寸、标志及峰值。此资源范围不包含宿主分配、栈、分配器元数据和进程内存；该托管宿主不用于计时。

计时使用 Rust 独立原生宿主，记录真实进程创建身份、加载路径、基址、12 个导出地址、两个宿主循环地址、输出地址、QPC 及线程／进程 CPU 时间。设置并恢复线程亲和到 mask=4，验证窗口起止 CPU 为 2，检查 CLR 未加载。正式运行之前，七个调度索引各做无预热、128 次调用、两镜像样本的完整正控制；另实际启动一次错误预期负控制。正确性预检允许短于 QPC 分辨率的零计时，不能参与性能统计；正式样本必须为正计时且接受 1ms 资格门槛。输入与 DLL 的调用前后指纹必须相同。

当前协议为 revision=2，原四角色批次的冻结协议保持在独立归档。固定协议在 `timing.py:policy()`：

- 全部六种扫描 × 长度 `0,1,7,17,257,4096`，种子为偶数长度 `int.MinValue`、奇数长度 `int.MaxValue`。长度零每窗 `16,777,208` 次，其他长度 `min(262144,max(256,8388608//length))` 次。输出含八个哨兵的最大缓冲区恰为 64MiB，无自适应预算。
- 六角色为 Sharpest A/B、Rust 导出复用 A/B、Rust 内部函数 A/B，A/B 是两个文件名下字节相同的完整 DLL。每角色都有 scalar/batch 两种路径。每进程两次预热／12 样本，七个独立进程；每案例两路径各自使用 `[0,1,5,2,4,3]` 的六个旋转排列，经固定重标记、重排和翻转后各镜像一次；六种排列各出现两次，每角色／位置与每有向邻接均恰为两次，路径次序也镜像。
- 每窗检查并保留全部实际整数结果的无损 RLE 与八个哨兵。窗口包含调用、目标分配、初始化、扫描、释放和输出写入；缓冲区重置、验证、RLE 和 I/O 在窗外。空输入批量路径可能折叠为快速填充，仍须保留并接受相同的资格检查。
- 每个进程先取六对镜像 log 比值的中位数，再对七进程取几何均值；总体对 36 项等权。七进程为重采样单位，精确 1,716 个多项组合、权重总数 `7^7`。十五比较 × 37 终点，每侧尾概率 `.05/(2*37*15)`；这是名义 bootstrap 多重比较分配，不是精确覆盖保证。
- 六个 A/A 比较族的全部区间须在 `[1/1.03,1.03]`，全部计时窗口须 ≥1ms。固定一次正式批次，资格失败仍完整披露，不能重采到通过。通过资格后，两条路径各自 Sharpest 对两个 Rust 版本的总体上界均 ≤1.10 才能标记本范围探索门槛通过；单项上界 >1.25 全部披露。

上述六角色协议不评估父版／候选变化。`performance_acceptance` 固定为 false；本实验不新增 GC 比较、全进程内存或完整语言验收。所有原始证据仅在本机忽略目录，源脚本和结果总结入库；历史回放需恢复独立归档，普通源码验证不依赖历史产物。

旧导出复用和普通内部函数版本同时纳入计时，不依据快慢删除其中一个；主对照优先普通内部函数版本，同时完整报告两组 Sharpest/Rust 和 Rust 内部／导出复用的差额。新增参考写法的影响与生产编译器优化分别判断。

## 后置释放守卫候选：准备与正确性

`cleanup.py` 是不计时的候选生成／复核工具。它从准备包冻结的编译器实现、项目配置和锁文件创建隔离编译器，补齐并冻结嵌入的 `lib/Sharpest.Text/Utf8.sp`，只将现有 drop guard cleanup 字符串增加 `jump-threading`；默认编译器源码保持原样。它使用真实编译器生成候选，从准备包保留真实父版，避免将文本 IR 重解析后的对象混称为生产父版。Rust 两个版本仍由原准备包完整保留和复核。

在仓库根目录使用 PowerShell 7，选择尚不存在的目录：

```powershell
dotnet build src/Sharpest.Cli -c Release --no-restore
py -3 -X utf8 benchmarks/sequence-batches/test_cleanup.py
py -3 -X utf8 -O benchmarks/sequence-batches/test_cleanup.py
py -3 -X utf8 benchmarks/sequence-batches/study.py prepare src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll artifacts/drop-guard-prepared
py -3 -X utf8 benchmarks/sequence-batches/cleanup.py run artifacts/drop-guard-prepared artifacts/drop-guard-candidate
py -3 -X utf8 benchmarks/sequence-batches/cleanup.py verify artifacts/drop-guard-candidate
py -3 -X utf8 -O artifacts/drop-guard-candidate/source/cleanup.py verify artifacts/drop-guard-candidate
```

候选包校验 66 项编译输入中只有规定的一个文件发生一处字符串替换，保存实际构建命令、完整编译器输出及原始产物指纹。四个父版／候选 O0/O2 库使用原完整整数与 IAT 资源宿主验证；O0 的 IR／优化后 IR／对象须与真实父版一致。验证时用冻结候选重新编译到临时目录，逐字节核对 IR、优化后 IR、对象和 DLL。12 项回归另检查属性恢复、不变／变化／别名条件、可观察调用、volatile／atomic 写入和零次循环的失败边界，测试直接生成夹具，不依赖历史产物。

`timed`、`performance_acceptance` 和 `production_change` 均为 false。对象或 DLL 变小不能代替速度测量；现有六角色 `timing.py` 也不能验收这个候选，因为它没有父版／候选各自的 A/A。下节独立八角色协议同时保留父版、候选、两个 Rust 参考、同一模块的 A/A、全部 36 项与两条路径，通过资格及回归后再决定是否采用。准备包与候选包需一起归档，历史复核需恢复记录的准备包、工具及路径；普通源码准备不依赖旧批次。已观察到的失败、实际代码和本轮结果见 [释放守卫候选记录](../../docs/2026-12-30-序列扫描释放守卫候选.md)。

## 父版／候选与双 Rust 八角色计时

`candidate-timing.py` 和 `candidate-host.rs` 是独立协议，不改旧六角色脚本或冻结证据。四个真实模块分别为父版、候选、Rust 导出复用和普通内部函数，每个分为 A/B 两个调度角色。**每对 A/B 加载同一个绝对路径，必须具有同一个 HMODULE 和相同的 12 个导出地址**；引用计数增加两次，结束时对应释放两次。这个 A/A 检查同一调用目标上的调度／计时噪声，不控制四个实现间的模块布局与地址差异，不能据此认定旧批次失败原因已找到。

在计时前冻结 `candidate-timing.py:policy()`，保持原 36 项、两路径、预算、两个预热、七进程、mask=4、1ms 最短窗口及 ±3% A/A 阈值。八旋转排列 `[0,1,7,2,6,3,5,4]` 经固定重标记、重排／反转及镜像，每路径 16 样本，各角色／位置与有向邻接均两次；七种加载次序不完全平衡八个角色的位置。每进程用八对镜像 log 比中位数，跨七进程几何均值；24 比较 × 37 终点，bootstrap 每侧 `.05/(2*37*24)`，不声称精确覆盖。

采用候选的运行门槛预先规定为：八个 A/A 族全部 37 区间在 `[1/1.03,1.03]`，所有窗口 ≥1ms；两路径 candidate/parent 总体上界均 ≤1，全部 72 单项上界 ≤1.05；batch 的 reverse-0、span_reverse-0、control-0 上界各 <1；两路径对两个 Rust 参考的总体上界各 ≤1.10。所有相对 Rust 单项上界 >1.25 的案例完整披露。正确性、资源轨迹与完整候选编译器门禁是另行核对的前提；运行门槛不代表整体语言验收。只运行一个正式批次，失败保留，不能重采到通过。

```powershell
py -3 -X utf8 benchmarks/sequence-batches/test_candidate_timing.py
py -3 -X utf8 -O benchmarks/sequence-batches/test_candidate_timing.py
py -3 -X utf8 benchmarks/sequence-batches/candidate-timing.py run artifacts/drop-guard-prepared artifacts/drop-guard-candidate artifacts/drop-guard-timing
py -3 -X utf8 benchmarks/sequence-batches/candidate-timing.py verify artifacts/drop-guard-timing
py -3 -X utf8 -O artifacts/drop-guard-timing/source/candidate-timing.py verify artifacts/drop-guard-timing
```

准备／候选包来自上节，输出目录须不存在。启动前重新验证父版／候选来源与实际候选产物复现；冻结新宿主源码、依赖、编译命令、版本、四 DLL 和输入，再运行七个完整正控制及一个实际错误预期负控制。每窗保留全量实际结果的无损 RLE、全部哨兵、真实模块／地址、进程身份、QPC、CPU 时间和亲和恢复；回放须恢复三个包及记录的工具路径。普通协议测试不依赖历史产物。原始产物只存本机忽略目录。

第 271 轮唯一正式批次的 64,512 窗口／189,217,222,656 个完整结果通过，但同模块 A/A 仍有 130 个单项区间越界，另四个父版保护项越界，候选未采用。原分析漏列实际 `host.s`／`host.pdb` 导致全部采样完成后的清单拒绝，原包与失败保持；修正版只放在新包重放同一批数据，采样／政策／统计逐字核对保持，没有重采。已冻结旧失败包的修正回放使用 `replay <frozen-batch> <new-output>` 和 `verify-replay <output>`；正常新运行直接用上述已修正的 `run`。方法、双 Rust 全表、全部失败、实际身份及本轮历史回放命令见[八角色计时记录](../../docs/2026-12-30-释放守卫候选八角色计时.md)。

## 原窗口只读诊断

`diagnose.py` 离线重算原全部终点与门槛，核对同目标 A/A 的 CPU 记账、槽位、实际间隔和原中位数对应窗口。它读取 PE／原记录，不调用 `origins`、编译器、资源宿主或目标 DLL；原性能验收与全部失败保持，所有诊断始终不合格、不采用、不新增采样。CPU 差额不截零、不用于校正墙钟，槽位和位置摘要不作因果结论。普通测试只生成合成流，不依赖历史产物。

```powershell
py -3 -X utf8 benchmarks/sequence-batches/test_diagnose.py
py -3 -X utf8 -O benchmarks/sequence-batches/test_diagnose.py
py -3 -X utf8 benchmarks/sequence-batches/diagnose.py run artifacts/round271/timing-01 artifacts/round271/replay-01 artifacts/scan-diagnostic --batch-sha256 0a329cb8420c65b8fad11b8f3b50602d983e5c2321b49ecb884187406091182f --canonical-sha256 e84a8e266a6e6ef892c6b33e6035bbc690510a5d5af5f10dd3431117e330b238
py -3 -X utf8 benchmarks/sequence-batches/diagnose.py verify artifacts/scan-diagnostic
py -3 -X utf8 -O artifacts/scan-diagnostic/source/diagnose.py verify artifacts/scan-diagnostic
```

历史诊断须先恢复记录的原批次、修正包及其引用的准备／候选包和路径；整个输入包前后核对显式 manifest 指纹。正常成功的新批次可把同一目录同时用作 batch 与 canonical。第 272 轮完整读取 64,512 窗口，确认 CPU 非零记账步长公约数 15.625ms、37,776 个负差值、A/B 开始间隔中位 37.8706ms；最长窗也未直接进入该单元中央两对的取值。原 130 项资格失败和四个父版保护保持，详细范围、独立复核与下一步观察接入见[同目标计时诊断](../../docs/2026-12-30-扫描同目标计时诊断.md)。

## 执行设置守卫接入预检

`guarded-host.rs` 使用新的 `SCANB273`／`ENDSB273` 格式，原字节引用 `../fastenshtein/execution-observer/execution.rs`；旧八角色宿主和证据保持。新增的第十四个参数为 `normal` 或 `guarded`。两个设置均禁 boost、固定组 0／CPU2；每次目标调用的 QPC 窗口之外保存完整前后快照，CPU 差值覆盖更宽的观察区间，周期只保存原始值。成功尾部在原设置恢复并读回一致之后写出；错误预期导致专用进程中止，缺失尾部不能当作已恢复。

`guarded.py` **只做接入预检**，不会运行正式性能批次或授予资格。先固定四个原 DLL、源码依赖和实际 Rust 编译器，再运行原观察器的 42 个 busy／sleep／同核竞争控制；这组伴随控制使用原观察器可执行文件，不冒称扫描宿主自身的工作负载。随后在新扫描宿主运行七索引 × 两设置的完整预检，每进程 36 案例、两路径、八角色、两镜像样本、128 次调用，以及两个真实错误预期和一个非法设置拒绝控制。解析器检查实际模块／导出地址、身份、逐窗设置、原始计数、观察边界和真实恢复。原正式预算、调度、24 比较、八 A/A 和全部候选／Rust 保护保存在政策中，后续正式批次须另外冻结执行，不能以预检通过替代。

```powershell
py -3 -B -X utf8 benchmarks/sequence-batches/test_guarded.py
py -3 -B -X utf8 -O benchmarks/sequence-batches/test_guarded.py
py -3 -B -X utf8 benchmarks/sequence-batches/guarded.py prepare <parent-archive> <candidate-archive> <new-prepared> --parent-sha256 <digest> --candidate-sha256 <digest>
py -3 -B -X utf8 benchmarks/sequence-batches/guarded.py run <prepared> <new-preflight> --manifest-sha256 <prepared-digest>
py -3 -B -X utf8 benchmarks/sequence-batches/guarded.py verify <preflight> --manifest-sha256 <batch-digest>
py -3 -B -X utf8 -O <preflight>/prepared/source/benchmarks/sequence-batches/guarded.py verify <preflight> --manifest-sha256 <batch-digest>
```

源码、输入与所有构建产品在准备包中完整冻结；回放会只读核验原始父版／候选清单，需要先恢复相应独立归档。不能仅凭旧文档中的提交号代替实际输入身份，不能重复采样到通过。

第 273 轮完整预检与 42 个伴随控制通过，原始 16,128 窗口／2,064,384 返回值和 32,298 扫描快照复核一致。冻结测试时漏加 `-B` 的三份清单外缓存导致额外复核拒绝，已单独保留缓存并恢复原清单后重验；原采样没有重做。实际身份、只读与独立复核、失败边界和下一步正式资格见[扫描执行守卫接入](../../docs/2026-12-30-扫描执行守卫接入.md)。

## 守卫载体完整正式批次

`guarded-timing.py` 单独冻结正式政策，固定 `guarded` 设置，复用已通过 42 个伴随控制和 14 个完整预检的同一原生宿主与四 DLL。准备时显式固定旧预检 manifest，保存完整源码依赖和所有原始输入；解析器只增加可核对的输出文件名、显式模式和正式窗原始 QPC 秒数，旧默认入口回放必须保持一致。旧预检与执行模块保持字节身份，生产编译器不因本工具而自动修改。

当前源码相同的新版预检直接兼容，旧版只接受声明的解析器扩展；新批次先以当前工具 `prepare`。运行历史冻结协议须使用其 `source` 中的同版工具，不能绕过源码身份检查或覆盖已有批次。

正式批次先运行七个新预检进程和一个真实错误预期负控制，再一次运行七个正式进程；每进程 36 案例、两路径、八角色、两预热、16 样本，预算与旧八角色协议相同。全部 24 比较／888 终点、八 A/A、1ms／±3% 资格、父版回归和双 Rust 门槛原样使用，逐窗设置与恢复也须通过。完整保留所有窗口、负 CPU 差值和周期；不因观察数字筛样、校正或重采。通过运行门槛也不会自动发布整体语言性能／内存结论或采用编译器候选。

```powershell
py -3 -B -X utf8 benchmarks/sequence-batches/test_guarded_timing.py
py -3 -B -X utf8 -O benchmarks/sequence-batches/test_guarded_timing.py
py -3 -B -X utf8 benchmarks/sequence-batches/guarded-timing.py prepare <passing-preflight> <new-protocol> --manifest-sha256 <preflight-digest>
py -3 -B -X utf8 benchmarks/sequence-batches/guarded-timing.py run <protocol> <new-batch> --manifest-sha256 <protocol-digest>
py -3 -B -X utf8 benchmarks/sequence-batches/guarded-timing.py verify <batch> --manifest-sha256 <batch-digest>
py -3 -B -X utf8 -O <batch>/source/benchmarks/sequence-batches/guarded-timing.py verify <batch> --manifest-sha256 <batch-digest>
```

第 274 轮唯一正式批次完成 64,512 窗口／189,217,222,656 完整返回值及 129,045 正式快照，所有成功进程恢复原设置。但 16 项 A/A 区间越界，scalar `span_countdown-0` 候选／父版上界 1.122491 超过保护，继续不采用。新鲜七进程预检和实际负控制通过；全部 888 终点、24 总体有序重采样和六份一致报告复核见[守卫扫描完整计时](../../docs/2026-12-30-守卫扫描完整计时.md)。同版预检兼容修正仅影响后续准备，原批次与门槛保持。

## 守卫格式的离线诊断

`guarded-diagnose.py` 对 SCANB273 完整正式批次做只读回放。它先复算全部原终点／门槛，再提取原窗口序号、槽位、QPC、CPU 与周期、窗外观察括号及 A/A 中央配对；另保留 scalar candidate/parent 和 batch candidate/internal 两个排查家族的全部案例镜像引用。原资格、父版保护与双 Rust 越界保持，不执行编译／资源宿主／目标 DLL，也不重新采样。普通模型测试不依赖历史归档。

```powershell
py -3 -B -X utf8 -m unittest discover -s benchmarks/sequence-batches -p test_guarded_diagnose.py
py -3 -B -O -X utf8 -m unittest discover -s benchmarks/sequence-batches -p test_guarded_diagnose.py
py -3 -B -X utf8 benchmarks/sequence-batches/guarded-diagnose.py run artifacts/round274/timing-01 artifacts/scan-guarded-diagnostic --manifest-sha256 318646aed505fba8d1f78f87a660ba7f9a422b5ab9557dc2a3151550b1b17334
py -3 -B -X utf8 benchmarks/sequence-batches/guarded-diagnose.py verify artifacts/scan-guarded-diagnostic
py -3 -B -O -X utf8 artifacts/scan-guarded-diagnostic/source/benchmarks/sequence-batches/guarded-diagnose.py verify artifacts/scan-guarded-diagnostic
```

组合类型从原正式政策继承并在诊断 origin 中冻结，回放核对类型及完整 store／guard-store 来源依赖。thread／store 继续保留原两家族；guard-store 另保留 batch 候选／父版，全 36 案例与七进程合计 756 跨实现单元／24192 原窗引用。类型不能在诊断时覆盖，统计与原失败不变。完整原窗与实际代码对照见[组合候选回退与资格诊断](../../docs/2026-12-30-组合候选回退与资格诊断.md)。

历史回放须先恢复原批次及其政策／预检／载体引用的独立归档，保持记录路径关联；输入 manifest 在回放前后完整核对。输出目录须不存在，冻结源码操作始终使用 `-B`。CPU 差额与周期不用于修正墙钟，中央引用不等于根因。

第 275 轮复现 888 终点、2,016 个 A/A 单元和 504 个跨实现单元，原 16 项资格失败及父版回退保持；实际 DLL 空路径也已核对。两处差距、原窗口、静态路径检查的失败修正和验证范围见[守卫扫描机器码与窗口诊断](../../docs/2026-12-30-守卫扫描机器码与窗口诊断.md)。

## 只复制短存储路径的隔离候选

`store-paths.py` 在新的忽略目录复制真实父版编译输入，注入 `eng/candidates/NativeLlvm.StorePaths.cs`，按 CFG 和普通 store 选择、验证并复制一条短路径，保持非空工作臂一份。两个 C# 候选模板均不参与默认项目构建；测试模板用于独立源码快照的候选回归。脚本不修改工作区编译器，不计时，也不自动采用候选。

在仓库根目录用 PowerShell 7，选择尚不存在的准备／候选目录：

```powershell
dotnet build src/Sharpest.Cli -c Release --no-restore
py -3 -B -X utf8 benchmarks/sequence-batches/study.py prepare src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll artifacts/store-parent
py -3 -B -X utf8 benchmarks/sequence-batches/test_store_paths.py
py -3 -B -O -X utf8 benchmarks/sequence-batches/test_store_paths.py
py -3 -B -X utf8 benchmarks/sequence-batches/store-paths.py run artifacts/store-parent artifacts/store-candidate
py -3 -B -X utf8 benchmarks/sequence-batches/store-paths.py verify artifacts/store-candidate
py -3 -B -O -X utf8 artifacts/store-candidate/source/store-paths.py verify artifacts/store-candidate
```

准备／候选包需一起归档。候选冻结 67 项编译输入、嵌入的 `Utf8.sp`、模板、宿主、完整产物及构建命令；验证会重新编译并逐字节核对 O0/O2 的 IR、优化后 IR、对象与 DLL，同时复核真实父版和双 Rust 的完整结果／模块堆。O0 对象须与父版完全一致；O2 只允许六个 batch IR 定义改变，每个非空工作臂及 control noinline reader 保持一份。标量 IR 不变仍可能改变机器码布局，必须另查实际 DLL。

最终候选不使用 `loop-idiom`；较早的 memset 变体虽缩小对象，却增大 DLL，已放弃。第 276 轮实际候选、完整测试范围、字节相同的原观察关联、取消／失败、体积取舍及未计时边界见[短存储路径候选](../../docs/2026-12-30-短存储路径候选.md)。历史回放先恢复独立归档及记录路径，使用该包冻结的同版脚本；普通新准备不依赖旧批次。

短存储候选的独立计时复用前述守卫预检／正式协议，仅在准备载体时显式选择类型：

```powershell
py -3 -B -X utf8 benchmarks/sequence-batches/guarded.py prepare <parent-archive> <store-candidate-archive> <new-guarded-prepared> --candidate-kind store --parent-sha256 <parent-digest> --candidate-sha256 <candidate-digest>
py -3 -B -X utf8 benchmarks/sequence-batches/guarded.py run <new-guarded-prepared> <new-preflight> --manifest-sha256 <prepared-digest>
py -3 -B -X utf8 benchmarks/sequence-batches/guarded-timing.py prepare <new-preflight> <new-protocol> --manifest-sha256 <preflight-digest>
py -3 -B -X utf8 benchmarks/sequence-batches/guarded-timing.py run <new-protocol> <new-batch> --manifest-sha256 <protocol-digest>
py -3 -B -X utf8 benchmarks/sequence-batches/guarded-timing.py verify <new-batch> --manifest-sha256 <batch-digest>
py -3 -B -O -X utf8 <new-batch>/source/benchmarks/sequence-batches/guarded-timing.py verify <new-batch> --manifest-sha256 <batch-digest>
```

`--candidate-kind` 只在 `prepare` 声明；后续类型从冻结计划传递，默认 `thread` 保持。store 准备前会实际重新编译验证候选，冻结验证报告、完整依赖及真实四 DLL；回放不会重新执行目标或编译器。原生载体、预算、平衡调度、八 A/A、父版保护与双 Rust 门槛不变。新候选只运行一个正式批次，不重采原失败批次。身份接入、拒绝控制、完整结果及采用边界见[短存储路径完整计时](../../docs/2026-12-30-短存储路径完整计时.md)。

## 函数分节与分支填充隔离候选

`function-sections.py` 从已验证的实际父版与 store 候选分别复制编译输入，只在忽略目录内改变函数分节及分支填充：每个定义函数有独立命名代码节，保留原 32 B 分支边界设置，允许最多一个已有／新增前缀字节。两个编译器控制都应用同样改动；默认编译器保持。它不运行正式计时，不接入上述 `store` 计时类型，也不自动采用候选。

```powershell
py -3 -B -X utf8 benchmarks/sequence-batches/test_function_sections.py
py -3 -B -O -X utf8 benchmarks/sequence-batches/test_function_sections.py
py -3 -B -X utf8 benchmarks/sequence-batches/function-sections.py run <actual-parent> <verified-store> <new-section-candidate>
py -3 -B -X utf8 benchmarks/sequence-batches/function-sections.py verify <section-candidate>
py -3 -B -O -X utf8 <section-candidate>/source/function-sections.py verify <section-candidate>
```

先用前述 `study.py prepare` 与 `store-paths.py run` 建立两个输入包。新准备不依赖历史批次；历史复核需先恢复父版、store 与函数分节三个独立归档及其路径关联。候选冻结 66／67 项实际编译输入、依赖、工具身份和四个 O0/O2 库；验证重新编译并逐字节检查原始 IR、只增加函数 section 的优化后 IR、对象与 DLL。O0 两个对象须相同，O2 限制为六个 batch 代码节改变；其余各函数代码、对齐和按目标符号身份记录的重定位须完全保持。完整输出、哨兵与模块堆检查继续执行；代码节不变仍不保证链接地址、调用位移或速度不变。

机制诊断、失败探针、体积代价与验证边界见[函数分节与分支填充候选](../../docs/2026-12-30-函数分节与分支填充候选.md)。它仍需新的独立计时、同目标 A/A、实际父版保护、双 Rust 及其他真实任务保护；不得把旧 store 批次的比例当作新候选收益。

## 函数分节候选的五模块计时

`section-timing.py` 使用独立 `SCANB279` 格式，同批保留原生产父版、同样分节的父版控制、分节 store 候选、Rust 导出复用和 Rust 内部函数。每个实现有两个同绝对路径／HMODULE／十二导出地址的 A/A 角色；十角色采用十旋转及镜像的 20 样本调度，每个角色位置和有向相邻组合出现两次。七种加载次序不能完全平衡十个角色的位置，也没有跨实现地址相同的保证。

36 案例、每窗调用预算、两次预热、七进程、1ms／±3% 资格及原生产父版／双 Rust 门槛保持。新增候选／分节父版的总体上界≤1、单项上界≤1.05保护。全部35家族／1295终点进入统计，十个镜像配对的进程内 log 比中位数、七进程几何平均，bootstrap 两尾各分配 `.05/(2*37*35)`。分节父版／生产父版为归因控制，不代替原父版。失败资格下全部比值只作诊断；没有自动采用。

```powershell
py -3 -B -X utf8 -m unittest discover -s benchmarks/sequence-batches -p test_section_timing.py
py -3 -B -O -X utf8 -m unittest discover -s benchmarks/sequence-batches -p test_section_timing.py
py -3 -B -X utf8 benchmarks/sequence-batches/section-timing.py prepare <parent> <section-candidate> <new-prepared> --parent-sha256 <parent-digest> --candidate-sha256 <candidate-digest>
py -3 -B -X utf8 benchmarks/sequence-batches/section-timing.py preflight <prepared> <new-preflight> --manifest-sha256 <prepared-digest>
py -3 -B -X utf8 benchmarks/sequence-batches/section-timing.py verify-preflight <preflight> --manifest-sha256 <preflight-digest>
py -3 -B -X utf8 benchmarks/sequence-batches/section-timing.py freeze <passing-preflight> <new-protocol> --manifest-sha256 <preflight-digest>
py -3 -B -X utf8 benchmarks/sequence-batches/section-timing.py run <protocol> <new-batch> --manifest-sha256 <protocol-digest>
py -3 -B -X utf8 benchmarks/sequence-batches/section-timing.py verify <batch> --manifest-sha256 <batch-digest>
py -3 -B -O -X utf8 <batch>/prepared/source/benchmarks/sequence-batches/section-timing.py verify <batch> --manifest-sha256 <batch-digest>
```

准备前实际重新编译验证分节候选，冻结完整验证报告、依赖和五DLL。新载体先通过42伴随控制、14个normal／guarded完整预检、两个错误期望和一个非法profile拒绝，再冻结正式政策；正式前另七个新鲜预检和错误期望拒绝。唯一正式批次共100800窗口，每个实际逻辑值与两端哨兵在窗外检查并无损记录，设置／身份／地址和恢复逐窗核对。观察括号CPU、原始周期和负差值均保留，不作筛样或时间校正。所有目录必须不存在；冻结源码始终用`-B`。原生执行模块与旧载体的输入／标量及batch调用循环／checker保持，旧工具和旧失败批次保持。

新准备按前述步骤从当前源码建立父版／store／分节候选，不要求历史批次；历史回放需要先恢复原父版、store、分节候选及预检／正式协议引用的独立归档和记录路径。原始产物进入本机忽略目录，Git只保留可复用工具和结果总结。


## 未改函数配对链接控制

`paired-layout.py` 从已验证的实际函数分节父版／store 包建立新的实验链接控制。按两份真实 COFF 的完整函数记录识别共同与变化函数，将共同函数排在前面；只追加分组节名并更新名称引用，保留原指令、重定位、其他符号、字符串及两类IR。它需要两份对象，不是生产构建的排序算法，没有计时或自动采用。

```powershell
py -3 -B -X utf8 -m unittest discover -s benchmarks/sequence-batches -p test_paired_layout.py
py -3 -B -O -X utf8 -m unittest discover -s benchmarks/sequence-batches -p test_paired_layout.py
py -3 -B -X utf8 benchmarks/sequence-batches/paired-layout.py run <verified-section-pair> <new-paired-output> --manifest-sha256 <section-pair-digest>
py -3 -B -X utf8 benchmarks/sequence-batches/paired-layout.py verify <paired-output> --manifest-sha256 <paired-output-digest>
py -3 -B -O -X utf8 <paired-output>/source/paired-layout.py verify <paired-output> --manifest-sha256 <paired-output-digest>
```

先按前述 `study.py`、`store-paths.py`、`function-sections.py` 从源码建立输入；新准备不要求某一历史批次。`run` 先实际重编验证原分节包，冻结完整工具依赖和验证报告。四个原对象须原样重新链接复现原DLL，再生成新O0/O2父版／store、运行完整输出和模块堆宿主。对共同函数逐一核对真实DLL的RVA、完整链接字节、REL32目标及alignment，不能以对象字节相同代替链接后检查。复制源码、实际宿主和完整输入须与原输入一致，链接器及库身份必须保持。

`verify` 核对清单、依赖和命令，并在临时目录实际重新链接四库，逐字节复现DLL、重读完整布局／输出／模块堆流；它会执行链接器。冻结包及其源分节包、原父版／store和工具均需可用。历史回放先恢复独立归档与原记录路径，始终使用 `-B`。全部输出进入新目录，不覆盖已有证据。

配对包的计时须显式选择下述 `paired` 类型；默认仍为原函数分节候选。不要替换旧包的 DLL 或冒用旧计时比例。实际诊断、三十／九个共同函数证据、真实任务变化、失败控制和验证边界见[未改函数配对链接控制](../../docs/2026-12-30-未改函数配对链接控制.md)。


## 配对链接候选的显式计时输入

`section-timing.py prepare --candidate-kind paired` 接受上节 `paired-layout.py` 建立的配对包。默认 `section` 保留原行为与政策。类型只在准备时声明，后续预检、冻结、运行和回放均从冻结计划继承；不能在回放时覆盖。新旧共用原 `SCANB279` 格式与原生载体，格式相同不代表实际候选相同。

```powershell
py -3 -B -X utf8 benchmarks/sequence-batches/section-timing.py prepare <production-parent> <paired-output> <new-prepared> --parent-sha256 <parent-digest> --candidate-sha256 <paired-digest> --candidate-kind paired
py -3 -B -X utf8 benchmarks/sequence-batches/section-timing.py preflight <prepared> <new-preflight> --manifest-sha256 <prepared-digest>
py -3 -B -X utf8 benchmarks/sequence-batches/section-timing.py freeze <passing-preflight> <new-protocol> --manifest-sha256 <preflight-digest>
py -3 -B -X utf8 benchmarks/sequence-batches/section-timing.py run <protocol> <new-batch> --manifest-sha256 <protocol-digest>
py -3 -B -X utf8 benchmarks/sequence-batches/section-timing.py verify <batch> --manifest-sha256 <batch-digest>
py -3 -B -O -X utf8 <batch>/prepared/source/benchmarks/sequence-batches/section-timing.py verify <batch> --manifest-sha256 <batch-digest>
```

准备实际调用配对验证器，重新链接四库并复核共同函数的 RVA／完整链接字节／REL32 目标，沿配对包的冻结分节输入核对原生产父版。完整可执行验证器及依赖保存在 `candidate-verifier`，协议源码另行冻结。五模块依次是原生产父版、配对父版、配对 store、Rust 导出复用和 Rust 内部函数。既有 `layout` 名称在此类型下明确表示配对父版；没有跨 DLL 绝对地址相同的保证。

原十角色、七进程、20 样本、全部 36 案例、预算、预检、资格与 35 家族／1,295 终点门槛保持。预检通过不等于计时资格通过，静态布局相同不等于速度相同。只执行一个正式批次，保留全部失败和非空工作臂；不自动采用候选。回放只重读冻结数据，实际重新链接只发生在准备阶段的配对验证中。

新准备可从当前源码按前述工具顺序建立输入。历史回放先恢复生产父版、分节包、配对包及协议引用的独立归档与记录路径；原始 DLL、采样、日志、IR 和反汇编留在本机忽略目录。完整计时与验证边界见[配对链接候选完整计时](../../docs/2026-12-30-配对链接候选完整计时.md)。

## 释放守卫与短存储组合候选

`guard-store.py` 在独立源码副本中组合原 guard 线程化和 store 短臂特化，保留原纯循环清理及属性保护。复用私有 store 打包实例，旧工具、默认编译器和旧政策保持。冻结政策明确区分组合身份；兼容打包所保留的 `sharpest-store-o0/o2` 文件名不表示它是 store-only。不能把该包按旧 store 类型送入计时协议。

```powershell
py -3 -B -X utf8 benchmarks/sequence-batches/test_guard_store.py
py -3 -B -O -X utf8 benchmarks/sequence-batches/test_guard_store.py
py -3 -B -X utf8 benchmarks/sequence-batches/test_empty_scalar.py
py -3 -B -O -X utf8 benchmarks/sequence-batches/test_empty_scalar.py
py -3 -B -X utf8 benchmarks/sequence-batches/study.py prepare src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll artifacts/guard-store-parent
py -3 -B -X utf8 benchmarks/sequence-batches/guard-store.py run artifacts/guard-store-parent artifacts/guard-store-composed
py -3 -B -X utf8 benchmarks/sequence-batches/guard-store.py verify artifacts/guard-store-composed
py -3 -B -O -X utf8 artifacts/guard-store-composed/source/guard-store.py verify artifacts/guard-store-composed
py -3 -B -X utf8 benchmarks/sequence-batches/empty-scalar.py artifacts/guard-store-parent/rust_internal_o2.dll artifacts/guard-store-parent/rust_internal_o2-image.txt
py -3 -B -X utf8 benchmarks/sequence-batches/empty-scalar.py artifacts/guard-store-composed/sharpest-store-o2.dll artifacts/guard-store-composed/sharpest-store-o2-image.txt
```

准备／回放重编译实际 CLI 与 O0/O2 产物，保留实际生产父版、双 Rust 参考、完整值、八个哨兵和模块堆正控制。`empty-scalar.py` 核对 dumpbin 字节与实际 DLL，跟踪长度为零的有界标量路径；未知路径拒绝，计数不作为速度或内存结论。

完整语言验收需把 `NativeLlvm.StorePaths.cs` 及两套 candidate 测试复制到独立完整仓库快照，按组合补丁构建并运行原 `eng/verify.ps1`，再核对实际加载编译器和产物身份；打包回放本身不能替代这一步。原生新增测试源随候选包冻结。组合包使用下述显式类型接入正式计时，不自动采用。历史回放先恢复独立归档及记录路径，新准备可直接使用当前源码。实际双 Rust 路径、完整门禁与全部边界见[组合候选记录](../../docs/2026-12-30-释放守卫与短存储组合候选.md)。


组合计时沿用原四模块／八角色 `SCANB273` 协议。类型只在准备时声明，后续继承冻结政策；组合与 store-only 虽保留相同 DLL 文件名，准备前会调用各自实际验证器，回放也核对候选原政策、验证报告和声明类型一致，不能相互改标。旧 thread／store 的政策和结果保持。

```powershell
py -3 -B -X utf8 benchmarks/sequence-batches/guarded.py prepare <parent> <guard-store-composed> <new-prepared> --candidate-kind guard-store --parent-sha256 <parent-digest> --candidate-sha256 <composed-digest>
py -3 -B -X utf8 benchmarks/sequence-batches/guarded.py run <new-prepared> <new-preflight> --manifest-sha256 <prepared-digest>
py -3 -B -X utf8 benchmarks/sequence-batches/guarded-timing.py prepare <new-preflight> <new-protocol> --manifest-sha256 <preflight-digest>
py -3 -B -X utf8 benchmarks/sequence-batches/guarded-timing.py run <new-protocol> <new-batch> --manifest-sha256 <protocol-digest>
py -3 -B -X utf8 benchmarks/sequence-batches/guarded-timing.py verify <new-batch> --manifest-sha256 <batch-digest>
py -3 -B -O -X utf8 <new-batch>/source/benchmarks/sequence-batches/guarded-timing.py verify <new-batch> --manifest-sha256 <batch-digest>
```

36 案例、预算、七进程、16 镜像样本、两预热、24 比较／888 终点及原全部 A/A／父版保护／双 Rust 门槛保持。预检不授予计时资格；资格失败时全部比值只作诊断，不删窗、校正或重采到通过。准备／候选／预检／政策须一起归档，历史回放先恢复独立归档及记录路径，始终使用 `-B`。实际完整批次、决定和复核边界见[组合候选完整计时](../../docs/2026-12-30-组合候选完整计时.md)。

## 组合候选的独立前缀填充

`prefix-padding.py` 在实际生产父版和 `guard-store.py` 组合编译器的隔离副本中，保留32B分支边界配置，仅允许最多一个前缀字节。私有复用双编译器构建器，不增加函数分节。新准备可以从当前源码建立全部输入：

```powershell
py -3 -B -X utf8 benchmarks/sequence-batches/test_prefix_padding.py
py -3 -B -O -X utf8 benchmarks/sequence-batches/test_prefix_padding.py
py -3 -B -X utf8 benchmarks/sequence-batches/study.py prepare src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll artifacts/prefix-parent
py -3 -B -X utf8 benchmarks/sequence-batches/guard-store.py run artifacts/prefix-parent artifacts/prefix-composed
py -3 -B -X utf8 benchmarks/sequence-batches/prefix-padding.py run artifacts/prefix-parent artifacts/prefix-composed artifacts/prefix-candidate
py -3 -B -X utf8 benchmarks/sequence-batches/prefix-padding.py verify artifacts/prefix-candidate
py -3 -B -O -X utf8 artifacts/prefix-candidate/source/prefix-padding.py verify artifacts/prefix-candidate
```

`run` 先实际重编验证组合输入，构建两份CLI及O0/O2四库，运行完整输出和模块堆宿主。原IR／codegen IR须与各自实际输入逐字节相同，代码节名称／对齐／COMDAT保持，新O0两控制对象彼此相同，O2组合对象须实际变化。O0本身也可能改变编码，不能要求它等于旧O0对象。`verify` 核对全部来源、工具、补丁和实际命令，并实际重编四库逐字节复现产物；它会执行编译器。

输出的 `parent` 表示生产父版加prefix，`store` 表示 **guard-store组合加prefix**；同名DLL不能冒充旧store／guard-store计时输入。计时须显式使用下述prefix类型，不自动采用。完整语言门禁还需对完整独立快照依次应用组合补丁及prefix选项，加入原候选测试并运行 `eng/verify.ps1`，再核对真实加载及产物身份。

所有输出目录必须不存在；冻结包始终使用 `-B`。历史回放先恢复原父版、组合包和工具的独立归档及记录路径，原始产物只存Git外。实际Rust循环对照、正确性／资源、新门禁与未计时边界见[组合候选独立前缀填充](../../docs/2026-12-30-组合候选独立前缀填充.md)。

## 独立前缀候选的五模块计时

`section-timing.py prepare --candidate-kind prefix` 对上节候选实际重新编译验证，冻结完整验证报告及验证器依赖。默认仍为section，paired保持原行为；类型只在准备时声明，后续从冻结政策继承，验证时还核对该类型对应的冻结编译器政策，不能把同路径形状的prefix包改标为section。

```powershell
py -3 -B -X utf8 benchmarks/sequence-batches/section-timing.py prepare <production-parent> <prefix-candidate> <new-prepared> --parent-sha256 <parent-digest> --candidate-sha256 <prefix-digest> --candidate-kind prefix
py -3 -B -X utf8 benchmarks/sequence-batches/section-timing.py preflight <prepared> <new-preflight> --manifest-sha256 <prepared-digest>
py -3 -B -X utf8 benchmarks/sequence-batches/section-timing.py freeze <passing-preflight> <new-protocol> --manifest-sha256 <preflight-digest>
py -3 -B -X utf8 benchmarks/sequence-batches/section-timing.py run <protocol> <new-batch> --manifest-sha256 <protocol-digest>
py -3 -B -X utf8 benchmarks/sequence-batches/section-timing.py verify <batch> --manifest-sha256 <batch-digest>
py -3 -B -O -X utf8 <batch>/prepared/source/benchmarks/sequence-batches/section-timing.py verify <batch> --manifest-sha256 <batch-digest>
```

五模块依次是原生产父版、prefix父版、guard-store组合加prefix、Rust导出复用和Rust内部函数。既有 `layout` 角色在此类型中表示prefix父版，原生产保护仍单独保留。未增加函数分节，不要求不同DLL的绝对地址相同；每组A/A使用同一路径、HMODULE和十二个导出地址。

沿用SCANB279、十角色、七进程、20样本、36案例、预算、35比较／1295终点，以及原全部A/A、生产父版、同配置父版和双Rust门槛。42伴随控制、14完整扫描和三个原生拒绝通过后才冻结；正式前另七个新鲜扫描和错误期望拒绝。只执行一个正式批次，资格失败则全部比例只作诊断，不删窗、校正、改预算或重采到通过。回放只读冻结数据，不执行候选编译器或原生载体。

新准备按上节从当前源码建立全部输入；历史回放需先恢复独立归档及原记录路径。所有原始报告、DLL、窗口、IR和反汇编存Git外，完整结果与限制见[独立前缀候选完整计时](../../docs/2026-12-30-独立前缀候选完整计时.md)。

## 五模块原窗口诊断

`section-diagnose.py` 只读分析上述SCANB279五模块批次，类型从原政策继承，支持section／paired／prefix。先用原计时分析器核对完整结果、设置恢复和全部1295终点，再提取原窗口及镜像中位数引用；不会启动原生载体或重新编译。

```powershell
py -3 -B -X utf8 benchmarks/sequence-batches/section-diagnose.py run <frozen-five-module-batch> <new-diagnostic> --manifest-sha256 <batch-digest>
py -3 -B -X utf8 benchmarks/sequence-batches/section-diagnose.py verify <diagnostic> --manifest-sha256 <diagnostic-digest>
py -3 -B -O -X utf8 <diagnostic>/source/benchmarks/sequence-batches/section-diagnose.py verify <diagnostic> --manifest-sha256 <diagnostic-digest>
```

保留100800原窗、2520个A/A单元、50400个A/A配对，以及候选的scalar／batch分别对生产父版、同配置父版和内部Rust共1512个跨实现单元。每单元保留十组镜像的全部40个原窗口引用及原中央两组；引用在不同比较中可能重复，不代表新增采样。A/A间隔、槽位和CPU差值只作描述，不作校正、筛窗、替代资格或因果证明。

输出目录必须不存在；回放须提供对应诊断清单指纹。诊断冻结完整候选类型依赖，校验原解析器身份及原两套父版保护、Rust越界和失败决定。运行树中的规范计时解析器须与原批次逐字节相同；历史回放先在独立工作树恢复对应版本、被引用的完整独立归档及原路径。普通模型测试只用生成夹具。原始大报告、窗口和实际DLL继续存Git外。实际原窗、双Rust机器码和验证范围见[独立前缀候选回退与资格诊断](../../docs/2026-12-30-独立前缀候选回退与资格诊断.md)。
