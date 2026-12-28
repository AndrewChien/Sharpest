# Fastenshtein 静态模块晚期清理影响检查

这是已采用的第240轮结构选择清理的事后影响检查，生产编译器保持不变。目标是实际导出的完整 `Fastenshtein.Levenshtein.Distance`，Rust 为主要比较；不使用固定示例的常量传播代替真实模块。它不是第226轮初始化优化协议的重新验收，也不要求凭本次检查宣称新增提速。可复用模块的 O0/O2 实际 COFF 字节相同另记为静态事实，不给它追加计时结论。

协议源码先提交，再构建／验证和采样。before 使用第240轮之前已采用完整清理的 CLI（Compiler `f219808779068d22254acb06a68bbc4309db08bbbe1db1759acd3390734712ab`）；after 使用当前结构选择编译器的新鲜构建，必须与本轮完整语言门禁实际加载的编译器一致。duplicate 是 before DLL 的逐字节副本。准确 CLI 闭包、编译命令、实际库、宿主、源文件和全部记录留在本机忽略目录。

## 固定任务、观测与门槛

- 完整保留既有静态 Distance 的20项 UTF-16任务：长度8／64／256下 equal、near、different、unicode、unpaired 共15项，3项空输入，2项1024／16不对称输入。独立二维矩阵生成预期结果，孤立代理项按UTF-16 code unit处理。
- Calls只由输入尺寸决定：`n*m==0` 时4,194,304，否则 `ceil(8,388,608/(n*m))` 向上取32倍数并限制在[32,4,194,304]。不以观测时间调节预算。
- before／duplicate／after／Rust 四角色、7个顺序独立进程、每进程12样本、8次单调用预热，CPU2。每样本每角色32块，16组排列／逆序；12样本均衡覆盖全部24排列、位置及有向邻接。4个独立完整输出缓冲区均衡轮换。128块后才校验每个标量、RLE和写记录。正式共215,040块、4,452,059,136个完整计时返回值；不删离群值或短块。
- 统计量为每进程12个样本中32块服务和的配对log比中位数，再对7进程求几何平均。7进程精确bootstrap用1716组合及对应 `7^7` 权重。每种比较20项+main17非空聚合+all20聚合共22终点，每尾alpha=`.05/22`；聚合对case等权。不声称不同比较间联合覆盖。服务和不等于含间隔的整组吞吐。
- 资格：每个duplicate／before终点区间均须位于 `[1/1.03,1.03]`，所有角色逻辑服务和最短须≥5ms。资格失败则其他时间结果仅诊断。smoke永不授予资格。
- 保护：每个after／before终点上界≤1.03；每个after／Rust终点上界≤1.10。完整保留旧20项及main17，同时新增all20。任何失败如实保留，不以平均数覆盖单项，不豁免空输入或不对称输入。
- 唯一smoke和唯一正式批次，不追加采样、重采、删样本或看结果后改门槛。结果失败可引导后续独立修正，但本批证据与失败不可撤销。没有本轮新生产候选或必需新提速条件。

## 完整原生检查和回放

新建before／after／Rust各O0/O2共六库。每库完整262,864对输入结果与独立二维DP比较，另有64个保护页用例、20个别名用例、8个非法描述符独立进程（退出70），以及20个实际IAT堆窗口和20个独立17B正控制。原C#源码结果另存完整262,864对值作补充。实际堆检查分配／释放／realloc、请求字节／峰值／flags和结束存活，与父版逐项相同。请求／HeapSize口径不含栈、allocator元数据或进程RSS，不是Rust级总内存已经达标。

`verify-prepared`和`verify`会实际重执行六库的完整值、保护页、别名、非法描述符与堆检查；时序只校验保存的原记录，不重新计时。校验准确源文件、二级库存、输入编码、加载路径、实际导出RVA、宿主执行地址、独立PID／创建时间／CPU／QPC、所有排列、所有输出值及完整尾记录。`python -O`同样生效，不用assert作Python门禁。

```powershell
py -B -X utf8 benchmarks/fastenshtein/drop-impact/test_study.py
py -B -O -X utf8 benchmarks/fastenshtein/drop-impact/test_study.py
py -B -X utf8 benchmarks/fastenshtein/drop-impact/study.py prepare <before-cli/sharpest.dll> <after-cli/sharpest.dll> <new-prepared-dir>
py -B -X utf8 benchmarks/fastenshtein/drop-impact/study.py verify-prepared <prepared-dir>
py -B -X utf8 benchmarks/fastenshtein/drop-impact/study.py smoke <prepared-dir> <new-smoke-dir>
py -B -X utf8 benchmarks/fastenshtein/drop-impact/study.py run <prepared-dir> <new-formal-dir>
py -B -X utf8 benchmarks/fastenshtein/drop-impact/study.py verify <formal-dir>
```

所有输出目录必须新建；失败目录保留。历史回放先恢复独立归档中的源码、CLI和证据，并从该源码树运行相同命令。普通构建／测试不依赖这些本机历史产物。原始时序、二进制、日志、IR和归档不入Git，结果总结写入docs；Rust级全工作负载运行时间、总内存、GC补充比较和编译速度仍需另行验收。
