# 外部可写缓冲区与 Rust 对照

本实验直接把宿主分配并初始化的输入、输出区域交给 Sharpest／Rust C ABI，覆盖严格 UTF 转码、容量、失败保持、完整输出、两端及余部哨兵，以及 out int 同址／覆盖视图后的顺序复制。契约见 [RFC 0088](../../docs/rfcs/0088-writable-buffer-exports.md)，实际采用接口为 [Api.sp](../../examples/utf-transcode-buffer/Api.sp)。

`study.py` 负责完整行为对照，`timing.py` 另作原生计时；没有堆请求观察、栈用量、RSS、GC 或构建速度验收。避免了原 caller-buffer 探针的动态／固定栈数组差别，仍不能仅凭调用边界一致预判运行速度或整体内存达标。Python 只作独立严格编解码 oracle 与实验驱动，不进入生产目标或计时窗口。

需要 Windows x64、仓库固定的 .NET／LLVM 与可用的 Rust MSVC 工具链；脚本记录实际版本和参与的编译器指纹，不选择“最新版”。在完整 Release 构建后执行，输出目录必须尚不存在：

```powershell
py -B -X utf8 benchmarks/writable-exports/study.py prepare src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll benchmarks/results/writable-exports-new
py -B -X utf8 benchmarks/writable-exports/study.py verify benchmarks/results/writable-exports-new
py -B -O -X utf8 benchmarks/writable-exports/study.py verify benchmarks/results/writable-exports-new
py -B -X utf8 -m unittest discover -s benchmarks/writable-exports -p test_study.py
```

prepare 保存冻结的 Api.sp／Utf8.sp／UtfTranscoder.sp／Rust 参考／独立脚本，生成 O0/O2 四库、IR／对象等构建产物、工具版本、全部输入及完整返回状态。verify 校验确切库存与每项指纹，独立重新生成严格预期并逐项检查记录，再实际加载四库重新调用。所有判断使用显式检查，`python -O` 不会移除；模型测试覆盖错误偏移、容量优先级、顺序别名、完整状态与首／中／尾字节损坏拒绝。

当前为修订 2：Sharpest 编译子进程显式使用 `x86-64` 和 LLVM 特性 `+cx16,+sse,+sse2,+sse3,+sahf`；Rust 使用 `x86-64` 和稳定前端特性 `+cmpxchg16b,+sse,+sse2,+sse3`，其固定 MSVC 目标默认的 `sahf` 通过最终 IR 一并严格核对。保存真实构建命令、子进程信息及 Sharpest 后端源码身份，明确本次编译单元的配置。Rust 预编译标准库仍由固定工具链提供，不声称重编了标准库，也不把本实验配置视为 Sharpest 默认部署要求。

同一次 rustc 命令加 `save-temps`，保存每个 O0/O2 主 CGU 的 `.no-opt.bc` 和优化后 `.bc`，以及 `.ll`／`.s`／`.o` 与公开输出的逐字节对应。校验器检查 bitcode 头、完整指纹、真实命令和最终 IR 的有效 CPU／特性；没有用另一份 O0 产物冒充 O2 的优化前 IR。原始 bitcode 保留为二进制 LLVM IR，本入口不依赖系统安装 LLVM22 的文本反汇编工具。

冻结后可在 Windows x64 上从归档脚本独立复核，无需仓库或重新编译：

```powershell
py -B -X utf8 benchmarks/results/writable-exports-new/source/study.py verify benchmarks/results/writable-exports-new
```

Rust 先验证原始描述符再建立借用，结果复制发生在切片借用结束后。可写区域按字节与只读来源分离；out 标量覆盖在调用结束后才发生。没有隐含的输出栈数组或转换输出 Vec。宿主存储和完整进程成本仍需另测。原始产物仅保存在忽略目录，不进入 Git。

## 流式输出计时

同一只读输入的每次调用写入独立、已初始化的调用者输出槽；三角色在每个镜像对内使用同一池地址。每个窗口后检查所有调用的完整输出槽、两端及余部哨兵、完整输入与三个标量字段。计时包含原生间接调用、严格验证／计数／转码、输出与 out 写入、状态存储；分配、重置、完整比较和序列化在窗口之外。这是流式独立输出负载，不代表反复复用同一个目标缓冲区的缓存状态，也不与旧的库内分配及完整比较计时直接计算改进比例。

保留原 42 项完整输入，增加 8 项少一个输出元素的容量失败，共 50 项、34 成功／16 失败。固定调用预算受输出池加状态数组 64 MiB 限制；该上限不是宿主或进程总内存。两份完整字节相同的 Sharpest O2 DLL 分别作为 a/b，Rust O2 为第三角色，主比较固定 b/Rust，不按结果挑选角色。

修订 2 保留全部 50 项完整输入与预期，将有效非空且小于 128 字节的调用预算统一从 131,072 提高到 524,288，本套件实际影响 16 项 tiny 案例，其余预算不变。输入 magic `0x00890002`、结果 magic `UTFBF208`、种子 `0x5EED8902` 将新协议与前版分开；1 ms／3% 资格门槛及统计保持。必须重新准备 study 和 protocol，不能把前版产物或样本混入修订 2。单批采样结果与限制见[特性对齐与窗口预算](../../docs/2026-12-28-外部缓冲区特性对齐与计时.md)。

每批固定 7 个原生进程、每进程 6 个镜像对、每案例／角色 8 次完整批次预热，CPU2／mask4。所有 50 单项及 all／success／failure／decode／encode 五项聚合的 b/a 区间都必须落入 `[1/1.03,1.03]`，且所有窗口至少 1 ms，才具备 A/A 资格。进程级精确加权重采样共 1,716 个计数组合，权重合计 `7^7`；每侧尾概率 `.05/55`，三组比较分别报告，不声称合并覆盖。A/A 失败时 Rust 比率仅作诊断；只有取得资格且固定 b/Rust 的 all 上界不超过 1.10，才通过这一批的探索门槛。所有单项上界大于 1.25 的差距保留。没有候选采用入口，不重采来争取通过。

先完成新 study 准备，再冻结协议、模型及原生负控制，最后运行一批。采样期间不要同时构建、测试或作堆观察；输出目录均须尚不存在，正式批次失败也保留：

```powershell
py -B -X utf8 benchmarks/writable-exports/timing.py prepare benchmarks/results/writable-exports-new benchmarks/results/writable-utf-protocol-new
py -B -X utf8 -m unittest discover -s benchmarks/writable-exports -p 'test_*.py'
py -B -O -X utf8 -m unittest discover -s benchmarks/writable-exports -p 'test_*.py'
py -B -X utf8 benchmarks/writable-exports/controls.py build benchmarks/results/writable-exports-new artifacts/writable-utf-build-controls-new
py -B -O -X utf8 benchmarks/writable-exports/controls.py build benchmarks/results/writable-exports-new artifacts/writable-utf-build-controls-optimized-new
py -B -X utf8 benchmarks/writable-exports/controls.py native benchmarks/results/writable-utf-protocol-new artifacts/writable-utf-native-controls-new
py -B -X utf8 benchmarks/writable-exports/timing.py run benchmarks/results/writable-utf-protocol-new benchmarks/results/writable-utf-timing-new
py -B -X utf8 benchmarks/writable-exports/timing.py verify benchmarks/results/writable-utf-timing-new
py -B -O -X utf8 benchmarks/writable-exports/timing.py verify benchmarks/results/writable-utf-timing-new
py -B -X utf8 benchmarks/writable-exports/controls.py records benchmarks/results/writable-utf-timing-new artifacts/writable-utf-record-controls-new
```

prepare 实际重放四库全部行为，编译并执行三个原生宿主测试，再作 750 次 check 模式原生调用；run 记录冻结计划、真实启动信息、进程／线程／模块／导出地址、时钟、CPU、电源和前后后台进程快照。结果保存每次实际三个标量与完整比较标志的无损 RLE，不保存每次转换数组；数组逐项比较由冻结的原生宿主在计时结束后实际执行。verify 独立重建全部预期，检查每个调用的元组、标志、顺序、时钟、CPU 与完整库存。负控制分别检查真实原生比较及刷新指纹后的记录语义拒绝，不只测试哈希不匹配。

归档后可用批次内 `protocol/source/timing.py verify <批次>` 独立复核；无需重新编译或恢复历史父版。完整行为的重新原生调用入口仍为批次内 `protocol/prepared/source/study.py verify <批次>/protocol/prepared`。复核输出写归档之外，不修改冻结库存。实际参与计时 DLL 的 PE／导出／反汇编和同次构建 IR 还应单独关联保留；调用者池预算和生成代码大小均不能代替实际内存验收。

verify 成功表示证据结构与内容通过复核，性能资格另看报告中的 `calibrated` 和 `exploratory_rust_gate_passed`。第 207 轮首批冻结校验器漏列已记录指纹的 `host.pdb`，其独立修正版仅修正可选符号库存接受，以精确源码 SHA256 识别前版协议并核对宿主源码不变；该批仍须使用它自己的修正归档，详见[前版计时记录](../../docs/2026-12-28-外部缓冲区UTF计时.md)。当前修订 2 使用严格的当前源码身份检查，不接受旧协议；所有历史冻结归档保持。


## ASCII 前缀解码候选

`AsciiPrefixCandidate.sp` 是尚未采用的独立编解码实验实现。当前 revision 6 将初始 ASCII 解码扫描改为 32 字节批量和 16 字节尾块，减少长前缀的循环/归约次数；保留 v5 的严格编解码验证、计数、短路径、失败保持及验证后转换。实现、Rust 生成代码对照、长边界测试和实际体积代价见[UTF 解码双块扫描候选](../../docs/2026-12-28-UTF解码双块扫描候选.md)。正式库和原数组接口保持。编码正确性、资源、生成代码及版本边界见[UTF 编码候选记录](../../docs/2026-12-28-外部缓冲区UTF编码候选.md)，解码细节见[非 ASCII 解码候选记录](../../docs/2026-12-28-外部缓冲区非ASCII解码候选.md)。候选的正确性／资源和机器码观察见[ASCII 解码候选记录](../../docs/2026-12-28-外部缓冲区ASCII解码候选.md)；机器码向量化本身不证明运行速度达标。

在 Windows x64 上从新目录准备候选／Rust O0/O2 四库，并完整比较原有 717 项行为组合：

```powershell
py -B -X utf8 benchmarks/writable-exports/study.py prepare-candidate src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll benchmarks/results/ascii-candidate-new
py -B -X utf8 benchmarks/writable-exports/study.py verify benchmarks/results/ascii-candidate-new
py -B -O -X utf8 benchmarks/writable-exports/study.py verify benchmarks/results/ascii-candidate-new
```

`prepare` 仍使用正式库。`prepare-candidate` 额外冻结 `AsciiPrefixCandidate.sp` 与明确修改解码和编码两条路由的 `CandidateApi.sp`，实际构建命令包含两者；版本、构建契约及报告明确标记 `ascii-prefix`。复核检查显式变体及精确 API／源码集合，防止缺失或多余候选文件造成混淆。两种准备共用原输入、容量、别名、严格 oracle 和有效 CPU／特性约束。各历史批次仍使用自己的冻结脚本。

这一入口仅提供完整行为和构建证据，不是候选采用入口。本轮没有新的计时或性能结论；已有流式 A/A 未取得资格，不能据此采用候选。将候选同时置于 A/A 两侧也只能检查候选自身的测量资格，不能替代与正式库及 Rust 的独立比较。


## 复用输出四角色计时

`hot_timing.py`／`hot_host.rs` 单独实现 64 槽复用负载，同时比较正式版相同 DLL 的 A/A、候选和 Rust，保留原 50 项完整输入与容量。每调用保存并在窗口后检查全部三个标量；窗口后只检查全部槽的最终输出、完整来源和保护，**中间被覆盖的输出不逐份验证**。宿主测试显式演示了这一观察边界；这项负载不替代前述流式独立输出计时。

固定 7 进程、6 镜像对、每角色每案例 2 次完整批次预热和新调用预算，CPU2／mask4；输入／输出 magic 和种子与流式协议分开。全部 A/A 区间必须在 3% 带内、窗口至少 1 ms；采用还要求候选／正式版整体上界≤0.98、解码≤0.95、全部单项≤1.05，以及候选／Rust 整体≤1.10。单批失败保留，不放宽门槛或重采。全部统计、限制、实际失败及复现见[复用性能验证](../../docs/2026-12-28-外部缓冲区复用性能验证.md)。

当前为 revision 4：每进程、每案例的六组镜像覆盖 12 个不同排列，每角色在四个位置各出现 3 次，每个不同角色的样本内有向相邻组合各出现 3 次。确定顺序由宿主与校验器分别生成，实际记录逐行核对并重新计数。输入/记录 magic 更新为 `0x00890004`／`UTFHR220`；旧协议必须使用自己的冻结脚本。统计、预算和采用条件保持。`prepare` 现在以 128 调用/窗口执行全部七进程的 12 样本顺序，共 16,800 检查窗口／2,150,400 调用，均不作为正式性能样本。设计、实际验证与限制见[UTF 复用位置平衡协议](../../docs/2026-12-28-UTF复用位置平衡协议.md)。

先用 `study.py prepare`／`prepare-candidate` 准备两个全新行为对照，再执行：

```powershell
py -B -X utf8 benchmarks/writable-exports/hot_timing.py prepare benchmarks/results/reuse-baseline-new benchmarks/results/reuse-candidate-new benchmarks/results/reuse-protocol-new
py -B -X utf8 benchmarks/writable-exports/hot_controls.py native benchmarks/results/reuse-protocol-new artifacts/reuse-native-controls-new
py -B -X utf8 benchmarks/writable-exports/hot_controls.py roles benchmarks/results/reuse-protocol-new artifacts/reuse-role-controls-new
py -B -X utf8 benchmarks/writable-exports/hot_controls.py protocol benchmarks/results/reuse-protocol-new artifacts/reuse-protocol-controls-new
py -B -X utf8 benchmarks/writable-exports/hot_controls.py check-records benchmarks/results/reuse-protocol-new artifacts/reuse-check-record-controls-new
py -B -X utf8 benchmarks/writable-exports/hot_timing.py run benchmarks/results/reuse-protocol-new benchmarks/results/reuse-batch-new
py -B -X utf8 benchmarks/writable-exports/hot_timing.py verify benchmarks/results/reuse-batch-new
py -B -O -X utf8 benchmarks/writable-exports/hot_timing.py verify benchmarks/results/reuse-batch-new
py -B -X utf8 benchmarks/writable-exports/hot_controls.py records benchmarks/results/reuse-batch-new artifacts/reuse-record-controls-new
```

正式计时期间不要并行构建、测试或堆观察。冻结后用批次自己的 `protocol/source/hot_timing.py verify <批次>` 独立复核，无需仓库或重新编译，输出写归档之外。verify 成功仅表示证据通过，是否取得资格和采用分别看 `calibrated`／`adoption_passed`；第 210 轮两者均为 false，候选保持实验状态。


第 211 轮修订了非 ASCII 验证/转换路径，第 212 轮以全新构建和唯一正式批次复用相同协议及全部门槛。完整逐项结果、A/A、采用失败和 Rust 差距见[非 ASCII 解码候选性能验证](../../docs/2026-12-28-非ASCII解码候选性能验证.md)。该批仍未通过全部采用条件，正式库保持；历史归档不改写。


第 214 轮对 revision 3 编解码候选使用第 213 轮已验证产物和新协议目录，保持全部资格/采用门槛。完整结果见[UTF 编解码候选性能验证](../../docs/2026-12-28-UTF编解码候选性能验证.md)。该批未通过全部采用条件，正式库保持；旧失败和冻结归档继续保留。


第 216 轮对 revision 4 编解码候选使用第 215 轮已验证产物和新协议目录，保持全部资格/采用门槛。完整结果见[UTF 编码短路径性能验证](../../docs/2026-12-28-UTF编码短路径性能验证.md)。该批未通过全部采用条件，正式库保持；旧失败和冻结归档继续保留。


第 218 轮对 revision 5 编解码候选使用第 217 轮已验证产物和新协议目录，保持全部资格/采用门槛。完整结果见[UTF 编码计数分支性能验证](../../docs/2026-12-28-UTF编码计数分支性能验证.md)。该批未通过全部采用条件，正式库保持；旧失败和冻结归档继续保留。


## 只读计时诊断

`hot_diagnostics.py` 对匹配当前复用协议的完整冻结批次生成诊断 JSON。先运行原 `hot_timing.verify`，再提取全部窗口的 QPC、线程/进程 CPU 时间差、A/A 镜像对、各进程/案例估计量、角色顺序和模块地址，最后重新核对完整库存及清单身份。它不启动原生程序，也不重新采样、过滤记录或决定性能资格。

```powershell
py -B -X utf8 benchmarks/writable-exports/hot_diagnostics.py benchmarks/results/reuse-batch-new > artifacts/reuse-diagnostics.json
py -B -O -X utf8 benchmarks/writable-exports/hot_diagnostics.py benchmarks/results/reuse-batch-new > artifacts/reuse-diagnostics-optimized.json
py -B -X utf8 -m unittest discover -s benchmarks/writable-exports -p test_*.py
```

输出父目录须已存在，报告必须写在冻结批次之外。历史批次需要先恢复独立归档；协议升级后应使用归档中匹配的诊断脚本及依赖。CPU 计数与 QPC 的采样范围不同，保留有符号差值；其最小正差或 GCD 只描述本批观察值，不能据此估算抢占时间。进程点值、位置分布和模块地址均不作为剔样或因果归因依据。完整方法、两批分解与验证边界见[UTF 复用计时诊断](../../docs/2026-12-28-UTF复用计时诊断.md)。


第 221 轮对已冻结的 revision 4 位置平衡协议执行一份独立正式批次，继续使用未变化的 v5 候选与全部采用门槛。实际分组平衡成立，但 7 个 A/A 终点越带，候选未采用。完整逐项、诊断边界及复现见[UTF 平衡调度性能验证](../../docs/2026-12-28-UTF平衡调度性能验证.md)；旧失败和冻结归档保持。


第 223 轮对第 222 轮冻结的 v6 双块扫描候选执行唯一正式批次，保持 revision 4 协议和全部采用门槛。实际分组平衡成立；A/A未取得资格，14 个 A/A 终点越带、0 个短窗口；候选未通过全部采用门槛，未采用。全部聚合/逐项、诊断边界及复现见[UTF 解码双块扫描性能验证](../../docs/2026-12-28-UTF解码双块扫描性能验证.md)；旧失败和冻结归档保持。


## 原生进程内存观察

`memory.py` / `memory_host.rs` 对相同完整协议输入独立观察 Rust、正式版、候选及空载 control，每角色7进程。复用原宿主的输入、原生调用、三个标量及最终64槽/来源检查；记录准备、DLL加载、预热、工作和卸载各阶段的当前工作集/私有提交、生命周期峰值及累计页错误。全部50案例的池和状态45,386,752 B在各角色中共同保留；control执行重置但不调用DLL，不用于跨进程相减得到“纯库”成本。

```powershell
py -B -X utf8 benchmarks/writable-exports/memory.py run benchmarks/results/reuse-protocol-new benchmarks/results/reuse-memory-new
py -B -X utf8 benchmarks/writable-exports/memory.py verify benchmarks/results/reuse-memory-new
py -B -O -X utf8 benchmarks/writable-exports/memory.py verify benchmarks/results/reuse-memory-new
py -B -X utf8 benchmarks/writable-exports/memory.py controls benchmarks/results/reuse-memory-new artifacts/reuse-memory-controls-new
```

`run`需要事先准备好的匹配协议，构建并测试独立原生观察宿主；输出目录须不存在。`verify`只读，`controls`会在新工作副本执行18次记录语义拒绝和3次实际错误预期调用。复核输出写归档之外。普通模型测试使用合成记录，不依赖历史批次。

第224轮的28进程、6,300窗口/806,400调用和403,200最终槽检查通过。首版校验器误拒绝最后快照与结束QPC同tick；原始批次/源码/失败日志保持，只读修正版仅为确切旧源码身份提供明确兼容，四入口结果一致。历史批次须使用其独立补充中的`replay-source/memory.py`，不能改写原冻结源码。全部实际数值、初次失败及复现见[UTF外部缓冲区进程内存](../../docs/2026-12-28-UTF外部缓冲区进程内存.md)。阶段快照/生命周期峰值不证明实际存活堆、零分配或整体内存达标，也不改变第223轮A/A失败及候选未采用状态。
