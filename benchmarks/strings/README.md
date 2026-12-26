# UTF-8 字符串实验

Sharpest 输入为 .sp；Probe、CostProbe、MeasureCosts 的 .cs 文件是验证和计时宿主。Rust 是运行性能、布局和原生代码的主对照，BCL 与 Python 仅提供独立正确性 oracle。

Kernels.sp / main.rs 覆盖动态构造、完整扫描、末尾不等比较和静态字面量。eng/strings-codegen.ps1 冻结实际 DLL、优化后 IR、DLL 反汇编、布局以及真实堆调用。原始 RFC 0031 证据见 benchmarks/codegen/2026-12-24-strings.md。

CostKernels.sp / costs.rs 增加相等和首部、中部、尾部不等的动态比较任务，Boundary.sp 提供带非零偏移的切片验证。CostProbe 对齐独立 BCL Rune oracle；Python 分析器另外以 strict UTF-8 codec 重算所有结果。切片外填充非法 continuation 字节，覆盖 ASCII 块前后、合法多字节编码、截断、过长编码、surrogate、超范围码点与错误位置。

BlockKernels.sp 是比较逐字节差异的专项输入：长度覆盖 0–129 及 191/192/193、255/256/257、511/512/513，对每个位置分别制造差异，包含 NUL 和不同尾长；另以四字节 UTF-8 字符逐位置改变续字节，覆盖 64 字节块和尾段。CostProbe 的额外测试检查全部 128–255 单字节在 0–65 偏移、五种尾长及四种切片对齐下的错误位置；这些专项不改变十八项正式计时任务。

运行下列命令前应先结束回归测试和其他编译，避免干扰正式时序。PreviousArchive 是上一轮已校验归档；工具复制其冻结编译器、CLI 和所有权程序集，并检查除运行库外的实现源码与当前相同。构建提交元数据可能让同一实现源码的程序集字节不同。两代 Sharpest 编译同一组任务源码，分别使用对应版本的内嵌运行库和外部 UTF-8 库。

默认基线为 2026-12-24-utf8-sequences-win-x64，已包含直接 UTF-8 序列验证与十六字节 ASCII/相等分块。入口同时支持归档的 sources/ 目录和 verification/sources.zip，将压缩源码解到本轮临时目录，不修改旧归档。

~~~powershell
./eng/verify.ps1
./eng/measure-string-costs.ps1 -OutputDirectory artifacts/new-string-costs
py -X utf8 eng/analyze-string-costs.py artifacts/new-string-costs
py -O -X utf8 eng/test-string-cost-evidence.py artifacts/new-string-costs
~~~

正式时序覆盖 252 / 65,532 字节和十八个任务。两个长度都能完整容纳中文和混合 Unicode 模式。每个实现运行七个独立进程，按 Previous/Sharpest/Rust 轮换先后顺序；每进程先预热，再随机任务顺序收集十五个固定调用数批次。小输入每批 4,096 次，大输入 32 次。循环在预编译 C# 宿主内运行，记录每次原生输出、批次时钟、宿主托管分配和 GC 次数。计时包含原生分配、填充、验证、计数/比较、释放、FFI 与输出写入；排除进程启动、加载、预热、oracle、编码和文件 IO。它不测纯比较吞吐，也不代表所有字符串 API。

统计先取每个进程每项任务的十五批中位数，再用七组配对进程比值做精确 bootstrap。全部 823,543 个有序重采样以 1,716 组多项式权重表示；十八个任务及总几何均值、两个比较方向共三十八项应用 Bonferroni 单侧 95% 上下界。完整计算同时由直接枚举有序重采样检查。旧版比较用于识别变化，Rust 主比较决定距离目标还有多远；不以筛选后的成功案例代替完整报告。

RustExploratoryGatePassed 按根设计第 17.8 节检查整体几何均值的校正上界是否 ≤1.10；RustPerCaseExploratoryGatePassed 另存更严格的逐案例诊断。旧分析器曾把逐案例条件用于前一个字段，本轮对齐既定设计，未改阈值或旧归档。单项 >1.25 仍须解释；任何探索标记都不代表完整语言或内存已验收。

内容相等现先比较 64 字节块，再处理 16 字节块和逐字节尾段；循环先确认剩余长度，再创建固定长度的安全 Slice。没有增加新的字符串表示或改变公共语义，扫描和比较仍使用普通安全 .sp。已知边界：ASCII 快径只处理前缀；首次非 ASCII 后按编码宽度直接验证，不构造标量；有效文本的 RuneCount 仍再次遍历字节。整个进程内存、分配器元数据、发布闭包体积和跨主机性能继续待验收。


ConcatKernels.sp / concat.rs 是二元字符串拼接的独立同语义对照。双方保留输入并读取结果、原输入的字节；Rust 使用借用切片 concat，不使用消费左侧的 String + &str。ConcatProbe 通过 Unicode 标量构造 BCL 字符串，Python 验证器另用 strict UTF-8 codec 重算输出与手写分配预期。

~~~powershell
./eng/string-concat.ps1 -OutputDirectory artifacts/new-string-concat
py -X utf8 eng/test-string-concat-evidence.py artifacts/new-string-concat
py -O -X utf8 eng/test-string-concat-evidence.py artifacts/new-string-concat
~~~

此入口保存实际 DLL、IR、DLL 反汇编、每侧 2,256 个输出和 128 份配对堆观察，包含一般、自身、单空和连接链四种内核。结果用未初始化分配并复制已有有效字节；单空输入仍需独立副本，双空输入无需分配。静态字面量会折叠，稳定只读输入的动态连接链会融合；Rust chain 使用单次多切片 concat，完整字节、新旧编译器资源对照和原生计时入口见 [连接链实验](../string-concat-chain/README.md)；有容量复用的 += 已由 RFC 0034 接通，使用下方独立入口。没有正式时序或总进程内存结论，细节见 RFC 0033 与 benchmarks/codegen/2026-12-24-string-concat.md；现有十八项构造/比较时序任务保持原范围。

## 容量复用追加

AppendKernels.sp / append.rs 覆盖空初值循环追加、循环二元连接赋回、动态初值自身追加和动态初值追加固定后缀。普通追加对照 Rust String::push_str，自身追加对照 String::extend_from_within(..)，二元循环对照借用切片 concat。AppendProbe 和 Python 分别用 Unicode 标量/严格 UTF-8 codec 重算结果，不复用原生字节填充器。

```powershell
./eng/string-append.ps1 -OutputDirectory 'artifacts/new string append'
py -X utf8 eng/test-string-append-evidence.py 'artifacts/new string append'
py -O -X utf8 eng/test-string-append-evidence.py 'artifacts/new string append'
```

本入口保存每侧 1,748 个输出、128 份实际堆观察、DLL、IR 与真实反汇编，检查容量复用、realloc、最终释放、flags 和峰值请求。后缀包括 ASCII、中文、emoji、组合符号和 NUL。空后缀无分配，动态扩容保留旧前缀，自身来源随搬迁更新；不用重复 UTF-8 验证。没有正式计时、总进程内存或完整语言验收结论；现有十八项构造/比较时序任务不包含本批追加。契约见 RFC 0034，实际 Rust 证据见 benchmarks/codegen/2026-12-24-string-append.md。

## 追加成本与独立进程内存

```powershell
./eng/measure-string-append-costs.ps1 -OutputDirectory 'artifacts/new string append costs'
py -X utf8 eng/analyze-string-append-costs.py 'artifacts/new string append costs'
py -O -X utf8 eng/test-string-append-cost-evidence.py 'artifacts/new string append costs'
```

此入口直接使用追加归档的同一对冻结 DLL，不重新编译内核。32 个固定任务包括四种操作、两档规模及四种文本；每侧七个独立进程，交替执行，每进程十次预热和十五个随机批次，保存全部计时输出。另以 Empty/Sharpest/Rust 各七个独立进程观察百万次 emoji 追加，堆回调在最后单独运行。冻结观察宿主通过本轮框架依赖配置显式启动，不要求复制完整自包含运行时。

首批总体 Sharpest/Rust 耗时比 0.949188、校正上界 0.970010，完整重放为 0.946850/0.976149；两批分别保留。长二元连接的中文、emoji 和组合文本仍有明确差距，ASCII 跨批波动，不以平均通过覆盖单项失败。双方百万次追加的峰值请求均为 4 MiB；AfterWork 已释放缓冲区，工作集/私有提交混有宿主、映像和 allocator 缓存，不能视为存活文本大小。统计家族为 32 个任务及总体的 33 项，逐项与总体门槛分开报告；方法与限制见 benchmarks/codegen/2026-12-24-string-append-costs.md。原有十八项构造/比较任务保持原范围，当前编译器沿用完整 5,594 项回归，不新增整体语言或 GC 速度验收结论。
