# 调用者缓冲区 UTF 转码与 Rust 资源对照

从仓库根目录执行，输出目录必须不存在：

```powershell
py -B -X utf8 benchmarks/utf-transcode-buffer/study.py prepare src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll artifacts/utf-transcode-buffer-study
py -B -X utf8 benchmarks/utf-transcode-buffer/study.py verify artifacts/utf-transcode-buffer-study
py -B -O -X utf8 benchmarks/utf-transcode-buffer/study.py verify artifacts/utf-transcode-buffer-study
py -B -X utf8 benchmarks/utf-transcode-buffer/test_study.py artifacts/utf-transcode-buffer-study
py -B -O -X utf8 benchmarks/utf-transcode-buffer/test_study.py artifacts/utf-transcode-buffer-study
```

prepare冻结实际生产Utf8.sp／UtfTranscoder.sp、比较探针、CLI与依赖、工具链、输入、O0／O2 Sharpest及Rust DLL、对象、IR和实际反汇编。默认x86-64，不增加CPU特性、LTO或PGO。普通克隆可重新准备，不依赖历史批次。

548种完整输入沿用严格转码行为矩阵，涵盖ASCII、BMP、补充平面、NUL／BOM／非字符、固定随机码点、各类UTF-8非法边界、每个高字节、代理项及前缀错误。每种输入加入去重后的零／差一个／精确／多三个输出单位容量，共1,749组合。Python严格编解码独立生成完整输出及原始错误偏移；非法输入优先于容量，容量不足时errorOffset=-1、written=0，所有失败保持目标。

每项调用两种路径：Into使用调用者栈存储；owned返回独立拥有数组，作为精确分配控制，忽略capacity参数。四库每库记录3,498个完整比较状态和3,499份校准／堆观察。Into探针检查返回值、written、原始错误偏移、每个输出元素、两端哨兵和未写余部。状态表示DLL内全部比较通过，**没有把转换数组导出保存**；verify重新执行所有原生调用并核对完整内容、输入不变性与记录，另向每库传入首／中／末位置被修改的预期输出、错误长度、状态和错误偏移，要求24个真实原生比较控制被拒绝。

Sharpest使用动态stackalloc的capacity+2元素，Rust稳定语言的桥使用固定65,538元素栈数组并截取本次区域；仅是有界比较探针，不能作为栈大小、进程内存或时序对齐证据。可写Span公共C ABI仍未开放；探针只导出只读输入、只读完整预期和整数，实际调用者可写输出在DLL内部建立。编译器测试另覆盖整个Unicode scalar域、全部单码元和只读输入保护页，不把这1,749个观察案例说成已保存整个Unicode域的原始转换数组。

沿用实际IAT HeapAlloc／HeapFree观察器，每库先进行17字节分配／释放校准。Into全部要求零模块堆请求；owned每个非空成功要求一次精确输出请求、零重分配且返回前全部释放，空／非法零请求。实际flags0／8分别保留，不要求Rust与Sharpest使用相同清零策略。宿主输入／预期存储在钩子窗口外，不将.NET宿主的GC或分配算成模块请求；观察不包含allocator元数据、栈提交或进程总内存。

verify校验精确目录清单和全部指纹，独立重建输入／预期／容量，不依赖Python assert。test_study.py无参数运行两个模型检查；传实际准备目录后，在独立副本中分别损坏完整状态、容量身份、虚构Into分配、释放计数、输入语义和记录清单，刷新指纹后仍须拒绝六类语义损坏。普通／-O均可执行，原证据保持不变。

本入口不计时，不使用模块堆请求推断Rust性能或整体内存达标。原有数组接口和其基准入口保留，旧A/A失败批次不改写；任何新优化仍须独立通过预定校准及采用门槛。公共契约见 [RFC 0087](../../docs/rfcs/0087-caller-buffer-utf-transcoding.md)。原始产物仅保存在忽略目录。
