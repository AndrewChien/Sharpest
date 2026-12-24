# Windows x64 按需 CPU 初始化：生产接入与 Rust 主对照

日期：2026-12-24。本轮从上一提交 a2fc2ead2e720d2a8e261d0c47f812ad35b3380a 继续，将 RFC 0035 接入生产 EXE/DLL。主对照仍是同一冻结 Rust cdylib，上一版 Sharpest 只用于判断本次改动的收益和回退。

生产批 32 项任务的 Sharpest/Rust 耗时几何均值为 0.952895，家族校正上界 0.955756；长连接相对上一版耗时下降约 17%–21%。同时，16 项普通/动态追加相对上一版慢约 2%–9%，完整保留。生产批没有校正下界大于一的 Sharpest/Rust 单项，并不等于每项都已证明更快；独立布局诊断还保留一项约 0.85% 的对 Rust 小回退。完整语言性能、内存和跨主机验收仍未完成。

## 生产改动

LLVM 生成最终 x64 COFF 后，检查未定义 external、非 common 的 memcpy/memmove/memset 符号引用，跳过 auxiliary records。只有实际外部引用才生成独立 startup IR/对象，未使用声明、完全内联复制和纯标量不触发。没有新增公共配置或 C# 源码语义。

EXE 的按需入口先调用 MSVC __isa_available_init，再进入旧 sharpest_entry；DLL 仅在 DLL_PROCESS_ATTACH 调检测，其他原因返回 TRUE。首次用户执行发生在检测之后，导出包装没有新增锁或判断。无须检测的 DLL 保留 /noentry，EXE 保留旧入口。原程序对象字节与上一版一致；初始化是单独的链接输入。

继续 /nodefaultlib，从相同 MSVC 14.51.36231 的 libcmt/libvcruntime 按需取成员。没有完整 CRT 启动，没有新增 VCRUNTIME/UCRT DLL 依赖，没有硬编码本机 AVX2。实际加载的生产 O0/O2 DLL 在首次导出前均读到 IsaAvailable=5、Favor=2，上一版为 1、0。符号由伴随 map 定位，并逐字节核对伴随映像与生产映像的 .text/.data、RVA；观察读取的是生产 DLL。

本机覆盖实际 i9-9900 的 AVX2/ERMS。检测代码保留 CPUID、OSXSAVE、XGETBV 判断和低 ISA 回退；替身检测器验证顺序，不代替旧 CPU 实机验收。以后更换 MSVC 必须重新检查检测器在 DLL 入口中的调用约束和依赖。

## 正确性与时序方法

完整 eng/verify.ps1：Release 构建零警告、零错误，5,612 项测试通过，零失败、零跳过，26 个原生示例通过。26 项启动/内存原语专项另行通过，其中新增 18 项；覆盖 O0/O2 触发条件、EXE/Main 顺序、DLL 非附加原因、64 个并发导出、卸载重载、同路径重建忽略旧 startup 旁文件，以及初始化后保护页/完整缓冲区/重叠/自移动/null 零长度。开发阶段的编译和断言失败日志与修正后记录一并保留。

生产批使用相同测量宿主，只替换生产/上一版编译器 DLL；上一版编译器、Rust DLL 和计时循环从上轮冻结归档取出。两档优化的 scalar/copy/append/fill 实际 DLL/EXE 与程序对象全部保存；EXE/DLL 同名对象另存为带完整扩展名的副本，避免相互覆盖导致证据错配。

三方各七个独立进程，按组轮换顺序；每进程每项 10 次预热、15 个随机顺序样本。计时包括 native 调用和输出写回，排除构建、加载、初始化、预热、编码与结果校验。每项先取进程内中位数，再按配对进程对数比汇总；总体对 32 项等权几何平均。精确 bootstrap 枚举 7^7=823,543 个有序重采样的等价多项式权重，按三组各 32 单项加总体、以及六个启动指标共 105 项做 Bonferroni 校正。

生产批独立核验 6,992 个边界输出、10,362,240 个计时输出；启动另有 14 个独立 worker、896 次计时 DLL 调用和 896 次计时原生 EXE 启动。记录 PID 与 ProcessStartUtc，允许 Windows 合法复用已退出 PID。所有批次均保留，没有按回收或不利结果删样本。

## 生产批结果

以下均为耗时比及校正下界–上界，小于一表示分子耗时较少。

| 比较 | 总体（下界–上界） |
|---|---:|
| Production/Rust | 0.952895（0.949548–0.955756） |
| Production/Previous | 0.986282（0.978470–0.992043） |
| Previous/Rust | 0.966149（0.959539–0.975336） |

长连接 concat_loop(4096)：

| 文本 | Production/Previous | Production/Rust |
|---|---:|---:|
| ASCII | 0.792514（0.721333–0.862347） | 0.961561（0.906214–1.051731） |
| 中文 | 0.828205（0.806874–0.857048） | 0.964001（0.935197–0.990059） |
| emoji | 0.817329（0.787808–0.848145） | 0.977353（0.937148–1.010155） |
| 组合/NUL | 0.831244（0.812850–0.846592） | 0.990554（0.947629–1.019118） |

普通追加的回退不能由总体收益抵销。以下 16 项 Production/Previous 的校正下界全部大于一：

| 操作 | 次数 | 文本 | Production/Previous（下界–上界） |
|---|---:|---|---:|
| append | 257 | ASCII | 1.046107（1.039304–1.053575） |
| append | 257 | 中文 | 1.029730（1.023440–1.034307） |
| append | 257 | emoji | 1.022056（1.016708–1.028543） |
| append | 257 | 组合/NUL | 1.021177（1.013086–1.027958） |
| append | 65,536 | ASCII | 1.082410（1.076301–1.088302） |
| append | 65,536 | 中文 | 1.045950（1.037656–1.051320） |
| append | 65,536 | emoji | 1.044885（1.033199–1.059752） |
| append | 65,536 | 组合/NUL | 1.042651（1.030987–1.054853） |
| dynamic_append | 257 | ASCII | 1.053235（1.046356–1.058759） |
| dynamic_append | 257 | 中文 | 1.034534（1.029330–1.037471） |
| dynamic_append | 257 | emoji | 1.027515（1.021458–1.033127） |
| dynamic_append | 257 | 组合/NUL | 1.027150（1.016054–1.036785） |
| dynamic_append | 65,536 | ASCII | 1.091957（1.078183–1.102968） |
| dynamic_append | 65,536 | 中文 | 1.048187（1.036134–1.056368） |
| dynamic_append | 65,536 | emoji | 1.033369（1.009290–1.054506） |
| dynamic_append | 65,536 | 组合/NUL | 1.039144（1.020019–1.053457） |

这些任务在生产批与 Rust 的比较仍接近或优于一。例如长 append 的四种文本比值约 0.9952–0.9997，区间均跨一。保留初始化接入是接受当前已量化的代价以消除长连接的主要差距，不把它描述为相对上一版逐项无回退。

## Rust 机器码主对照

实际参与执行和计时的双方 DLL/反汇编保存在 primary/native/。Sharpest 使用 LLVM 20.1.2 default<O2>，Rust 1.98.1 使用 LLVM 22.1.8、opt-level=2、panic=abort；均以通用 x86-64 Windows MSVC 为目标，优化器版本不同。本轮没有把 .NET JIT/AOT 当成代码生成基线。

| 实际导出所在函数 | Sharpest 字节 | Rust 字节 |
|---|---:|---:|
| append | 521 | 456 |
| concat_loop | 405 | 516 |
| self_append | 441 | 396 |
| dynamic_append | 537 | 481 |

表中是 PE .pdata 定义的所在函数范围，不含独立 helper，大小本身不证明快慢。本轮程序对象未变，Sharpest concat_loop 的两次复制调用仍在 RVA 0x1529/0x1538，链接目标改为 0x1D10；Rust 对应调用在 0x15CB/0x15DC，目标为 0x147D0。Sharpest 的 i32 长度上限分支和既有散列展开差异仍保留。CPU 初始化改善的是已链接内存函数的分派条件，不是宣称生成了与 Rust 完全相同的指令序列。

## 同一生产布局的隔离诊断

单独批次重新链接相同生产程序对象和 startup 对象，保留 sharpest_dll_entry，但使用 /noentry，并追加只用于诊断的检测函数与数据导出。前置检查要求诊断 DLL 与真实生产 DLL 的 .text/.data（包含节内填充）及导出函数 RVA 完全相同；只有这个检查通过才允许采样。.text 的 RVA/虚拟大小为 4096/5005 B，.data 为 16384/40 B。

在同一个诊断 DLL 上比较 Default 和 Initialized：前者保持映像默认数据，后者在计时前显式调用同一个 MSVC 检测器。Frozen 是生产批的上一版 DLL，Rust 仍是主对照。复用上轮冻结宿主和相同 32 项循环，四方各七个独立计时进程，顺序轮换并反转。此批独立应用 4×33=132 项家族校正，不与生产批合并为十四对样本。

| 隔离比较 | 总体（下界–上界） |
|---|---:|
| Frozen/Rust | 0.966774（0.954475–0.981879） |
| Default/Frozen | 1.019228（1.009606–1.030566） |
| Initialized/Default | 0.972181（0.963793–0.980487） |
| Initialized/Rust | 0.957950（0.938557–0.970153） |

Default/Frozen 重复了全部 16 项普通/动态追加回退，校正下界均大于一；此时两边 CPU 分派数据相同。因此这些回退不依赖检测后的 ISA/Favor 状态，不能归因于启动调用仍留在稳态热路径。同一布局 Initialized/Default 的普通追加大多接近一，另保留 append(257, emoji) 的约 0.73% 小回退（校正下界 1.000232）。该隔离批 Initialized/Rust 的 self_append(16, ASCII) 为 1.008507（1.000782–1.017482），也没有删除。

map 显示程序四个导出的 RVA/长度不变，但 memcpy 从上一版 RVA 0x1A40 移至生产版 0x1D10，模 64 的偏移从 0 变为 16；检测器在 0x1A30，启动 stub 在 0x1A10。小长度 memcpy 的路径没有读取 ISA/Favor。结果支持继续调查链接后的代码位置、分支目标和对齐，但本实验没有单独干预 memcpy 的对齐，不能声称已经证明某个具体地址是唯一根因。本轮不为本机微基准添加硬编码填充或特殊链接顺序。

隔离批另外核验 3,496 个边界输出与 13,816,320 个计时输出。生产批和隔离批计时线程的托管分配计数均为零，但分别记录 4/6 次宿主 Gen0 回收，具体窗口见两份 analysis.json 的 BatchesWithManagedCollections。它们不是 Sharpest 的目标 GC，也不能写成全部计时没有宿主 GC。

## 启动、体积与内存边界

暖态 DLL 启动每个实现各七个独立宿主，每 worker 对 scalar/copy 各做三次预热、32 个样本；每次加载后首次导出再卸载。EXE 记录进程创建/等待及观察记账时间。不是冷启动、冷页缓存或纯 CPUID 成本。首次导出以 count=0 运行，还含宿主调用桥的成本，不能把差值当成内存复制速度或检测器延迟。

下表前两列是各进程中位数的中位数，最后一列是配对进程中位数之差的均值及校正区间；两者不是同一个汇总量。单位 μs。

| 用例 | 指标 | Previous | Production | Production−Previous（下界–上界） |
|---|---|---:|---:|---:|
| scalar | LoadTicks | 632.950 | 623.750 | -18.714286（-33.778571–-10.807143） |
| scalar | FirstCallTicks | 1.700 | 1.700 | -0.007143（-0.142857–0.107143） |
| scalar | ExeTicks | 16255.500 | 16217.600 | -141.350000（-555.728571–308.628571） |
| copy | LoadTicks | 655.100 | 653.700 | -9.492857（-56.550000–21.200000） |
| copy | FirstCallTicks | 2.600 | 0.500 | -2.100000（-2.250000–-1.942857） |
| copy | ExeTicks | 17052.100 | 17067.800 | -270.421429（-1579.671429–700.028571） |

copy DLL 的加载差和两个 EXE 差区间跨零；scalar DLL 的负差发生在未增加任何启动代码的控制用例上，也说明这些观察不能被全归到初始化。本批不足以证明启动普遍更快。

| 优化 | 用例 | Previous 字节 | Production 字节 | 增量 |
|---|---|---:|---:|---:|
| O0 | scalar DLL | 2,560 | 2,560 | +0 |
| O0 | scalar EXE | 2,560 | 2,560 | +0 |
| O0 | copy DLL | 25,088 | 25,600 | +512 |
| O0 | copy EXE | 24,576 | 25,600 | +1,024 |
| O0 | append DLL | 41,472 | 42,496 | +1,024 |
| O0 | fill DLL | 4,608 | 4,608 | +0 |
| O2 | scalar DLL | 2,048 | 2,048 | +0 |
| O2 | scalar EXE | 2,560 | 2,560 | +0 |
| O2 | copy DLL | 5,120 | 6,656 | +1,536 |
| O2 | copy EXE | 5,120 | 6,144 | +1,024 |
| O2 | append DLL | 8,704 | 9,216 | +512 |
| O2 | fill DLL | 5,632 | 6,144 | +512 |

scalar 的代码/导入不变。O0 fill 没有实际外部内存函数引用，因此不初始化；O2 fill 产生 memset，按需启用。构建时序只有单次观察且带宿主热身差，原始值保留，不作为编译速度改善或回退的统计结论。

本轮没有重新测量目标堆、工作集、私有提交或 allocator 元数据。原程序对象相同不等于进程内存相同；启动代码与镜像体积增长已经单列。Rust DLL 的部署依赖不同，不能拿其较大的完整文件直接证明 Sharpest 内存更优。

## 冻结与复核

冻结目录：benchmarks/results/2026-12-24-cpu-startup-win-x64/。primary/ 是首批生产证据的完整原字节副本，包含源码、宿主、O0/O2 原生产物/反汇编、TRX、示例与失败开发日志。validation/layout.zip 是独立的同布局干预批；validation/smoke.zip 是较早的无正式时序构建/正确性预实验，不混入任何统计。两层指纹和父归档关系均检查。

生产证据的 32 类语义/指纹破坏检查在普通 Python 和 -O 下全部拒绝，并独立枚举 823,543 个有序 bootstrap 样本复核区间端点。同布局证据另外通过 22 类普通/-O 破坏检查，涵盖布局、程序对象、启动对象、宿主、分派、计时协议、输出与完整性。相关脚本和日志保留。源代码新增的正式计时与所有回归、重测试分开执行。

```powershell
py -X utf8 benchmarks/results/2026-12-24-cpu-startup-win-x64/verify.py benchmarks/results/2026-12-24-cpu-startup-win-x64 --worktree G:/Sharpest
py -O -X utf8 benchmarks/results/2026-12-24-cpu-startup-win-x64/verify.py benchmarks/results/2026-12-24-cpu-startup-win-x64
pwsh -NoProfile -File eng/measure-cpu-startup.ps1 -OutputDirectory "artifacts/startup reproduction"
pwsh -NoProfile -File eng/measure-cpu-startup-layout.ps1 -InputDirectory "artifacts/startup reproduction" -OutputDirectory "artifacts/startup layout reproduction"
```

下一步优先隔离并处理普通追加的链接布局回退，继续保持 Rust 对照、完整任务与失败案例；旧 CPU 实际执行、跨主机测量和 E06 文本真实模块迁移仍待完成。本轮没有实现一般共享对象、完整 C# 兼容或全语言性能/内存门槛。
