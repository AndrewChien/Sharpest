# 严格 UTF-8／UTF-16 转换与 Rust 对照

从仓库根目录执行，输出目录必须不存在：

```powershell
py -B -X utf8 benchmarks/utf-transcode/study.py prepare src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll artifacts/utf-transcode-study
py -B -X utf8 benchmarks/utf-transcode/study.py verify artifacts/utf-transcode-study
py -B -O -X utf8 benchmarks/utf-transcode/study.py verify artifacts/utf-transcode-study
```

prepare 冻结真实生产 .sp 库、探针、CLI、工具链、输入和全部产物。Rust 主对照使用 `str::from_utf8`／`char::decode_utf16` 验证，计算精确输出长度后建立 Vec，第二遍转换并逐元素比较。两侧完整调用都包含验证、计数、输出分配、第二遍写入、输出比较与释放；输入及预期数组由宿主借用提供，不计入模块内分配。

548项包含空、ASCII、中文、补充平面、NUL／BOM／非字符、各宽度非法边界、每个单字节、代理项错误、长输入与固定种子有效码点。每个 DLL 内核逐字节／逐码元比较完整输出及原始错误偏移；原始输出文件记录每次完整比较的状态码，**没有把转换数组从 DLL 导出保存**，也不把状态码说成原始转换内容。verify 根据 Python 严格编解码重新生成全部输入／预期数组、重放每个调用，并核验保存的状态、指纹和每项堆请求。

verify 另向每个实际DLL传入首／中／末位置被修改的预期输出，要求完整内容比较返回失败；分别验证错误输出长度、成功状态及无效偏移被拒绝。四库合计48项实际原生比较控制，防止仅以全零状态文件或始终返回成功的内核作为证明。

沿用实际 IAT HeapAlloc／HeapFree 观察器，先执行17字节分配／释放校准，再分别观察 Sharpest O0／O2 和 Rust O0／O2。非空成功要求一次精确输出请求、零重分配、调用结束全部释放；非法和空输出要求零模块堆分配。分配 flags 保留真实值，不要求两种运行库清零策略一致。实际请求不包含分配器元数据或进程总内存。

编译器测试另覆盖整个 Unicode scalar 域、全部单码元、切片、独立输出、只读保护页和四种实际资源配置。源码库契约见 [RFC 0086](../../docs/rfcs/0086-strict-utf-transcoding.md)。上述study.py不依赖历史批次、不采集时间，不以请求大小或代码长度推断运行速度。原始产物仅保存在忽略目录。

## 原生完整调用计时

以下入口独立于上述堆观察；采样期间停止并行构建、测试和堆观察。先完成 `study.py prepare`，再执行：

```powershell
rustc benchmarks/utf-transcode/timing-host.rs --edition=2024 -C opt-level=3 -C panic=abort -C target-cpu=x86-64 -o artifacts/utf-transcode-timing-host.exe
py -B -X utf8 benchmarks/utf-transcode/timing.py run artifacts/utf-transcode-study artifacts/utf-transcode-timing-host.exe artifacts/utf-transcode-timing
py -B -X utf8 benchmarks/utf-transcode/timing.py verify artifacts/utf-transcode-timing
py -B -O -X utf8 benchmarks/utf-transcode/timing.py verify artifacts/utf-transcode-timing
py -B -X utf8 benchmarks/utf-transcode/test_timing.py artifacts/utf-transcode-timing
```

计时宿主为不加载CLR的原生Rust EXE，调用实际生产Sharpest O2与Rust O2 DLL；宿主本身O3，不把Rust主对照改为O3。双方默认x86-64目标，不启用额外CPU特性、LTO或PGO，实际工具链版本保存在准备目录。宿主固定线程到CPU2／mask4，七独立进程轮换加载顺序，每项八预热、六组镜像顺序／十二样本，种子固定。每个计时窗口包含间接调用、完整转换、验证计数、输出分配／初始化、DLL内逐元素比较、输出释放和状态存储；输入及预期数组在窗口外构造。它测量含比较的完整调用，不声称是纯转换吞吐。

26项包括ASCII（含NUL）、中文BMP、补充平面、混合文本的双向短／长转换，两方向空输入，以及非法输入位于起始／末尾的短／长失败。名字中的32／4096是完整模式重复次数，不是字节数。非空正常案例每样本至少处理约1MiB输入；调用数固定为 `clamp(1048576 / max(sourceBytes,1),32,32768)`。非法起始案例实际只需检查首个序列，不把全部源长度当作已处理吞吐。输入和独立Python严格编码生成的完整预期内容写入同一二进制，UTF-16缓冲区对齐至少2字节。

每次调用返回完整比较状态，全部实际状态在窗口后校验并无损RLE保存；未导出转换数组。verify重建所有完整输入／预期数组，核验二进制、源码指纹、真实PID、进程创建时刻、宿主／DLL／导出地址、加载顺序、CPU、QPC、全部样本顺序和每个状态，拒绝尾随或缺失记录。`run`还先重放准备目录的548项四库行为／堆证据与48项原生比较控制；计时期间不安装堆钩子。

`test_timing.py`无参数时运行三项模型测试；传入实际计时目录时还核对七类损坏证据被拒绝，也可用Python `-O`重放。计时结束后，可追加 `<prepared-study> <new-heap-output>` 两个参数，对完全相同的26项输入和实际两份O2 DLL独立观察54份校准／堆记录，要求非空成功一次精确输出请求、空／非法零请求、零重分配且返回前全部释放。此观察使用.NET宿主，其运行与原生计时分开；模块堆请求不包含宿主存储或进程总内存。输出目录必须不存在。

每进程对六组镜像成对log比率取中位数，再对七进程求几何平均；26单项与all／decode／encode三个聚合构成29项家族。沿用精确1716个多项式重采样组合、权重总和 `7^7`，每尾alpha为 `0.05/29`；不宣称两个尾部或完整语言的联合覆盖。探索门槛为all聚合上界≤1.10，逐项公开上界>1.25的差距；成功退出只表示证据完整，必须另读 `exploratory_rust_gate_passed` 和全部案例。只采一个预定批次，不删除失败项或重采求通过。

该入口用于定位Sharpest／Rust差距，尚未建立同二进制A/A资格，不作为优化候选采用依据。它不覆盖独立进程内存、GC补充、端到端启动或编译速度；进程内多个DLL共享系统堆。保存实际二进制及准备阶段的优化前后IR／反汇编，以便将时间与实际热点联系起来；单项指令数量不能替代计时。
