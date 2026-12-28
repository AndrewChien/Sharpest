# Fastenshtein 单列路径完整影响检查

本协议补齐第241轮指出的第二输入长度1的性能覆盖，继续检查已采用的第240轮结构选择晚期清理，生产编译器保持不变。旧协议／旧证据不修改。先提交本协议，再新鲜构建、完成原生与完整语言门禁，最后执行唯一smoke和唯一正式批次。Rust是主对照，不以.NET取代；这仍是事后影响检查，不是新生产优化的实现前资格。

before固定为第240轮之前已采用完整晚期清理的CLI，Compiler为`f219808779068d22254acb06a68bbc4309db08bbbe1db1759acd3390734712ab`；after为当前结构选择编译器的新鲜构建，必须与本轮实际testhost加载的编译器一致。duplicate为before DLL逐字节副本。准确CLI闭包、实际native DLL、宿主、完整源文件和全部失败均冻结在本机忽略目录。

## 完整46项与固定预算

- 旧20项的输入和预期结果全部保持：长度8／64／256下五种UTF-16分布共15项、3个空输入、2个1024／16不对称输入；main17和all20聚合保留。
- 新增26项，第二输入均为一个孤立高代理码元`0xd800`。第一输入长度1仅有hit-all／miss-all两项；长度8、64、256、1024各有hit-all、miss-all、hit-first、hit-last、alternating、seeded-half六项，共24项。miss码元由0、`0xffff`、`0x4e2d`、`0xdc00`组成，固定LCG种子`0x5eed242a`。26对输入互异，不因结果删改分布。
- 预期结果由独立二维DP生成，并与单列闭式 `n - int(target in first)` 交叉检查。语义是UTF-16 code unit，Rust使用u16而非char。
- 第241轮最短逻辑服务为5.1709ms。采样前固定旧20项Calls为第241轮的准确2倍，以扩大其5ms门槛余量；旧输入、算法、结果和单次分配语义保持。新26项Calls为 `ceil(16,777,216/n)` 向上取32倍数并限制在[32,1,048,576]。不以本轮观测时间调预算。
- 四聚合为main17、all20、single26、all46，均对其case等权。46单项+4聚合组成每种比较50终点家族。正式总计494,592块、12,416,323,584个完整返回值。

## 测量与固定门槛

沿用已验证四角色carrier：7个顺序独立进程、12样本、8次单调用预热、CPU2；每角色32块，16组排列／逆序，12样本均衡覆盖全部24排列、位置与有向邻接。四个完整输出缓冲区均衡轮换，最大每区32MiB；128块后才校验每个标量、RLE和写记录。启动／加载／预热／校验／序列化不计，完整算法、每次分配／释放和返回值写入计入。

每进程取12个样本中32块服务和的配对log比中位数，再对7进程求几何平均；精确1716组合／`7^7`权重bootstrap。每尾alpha=.05/50，分别控制各比较的50终点，不声称不同比较间联合覆盖。服务和不等于含间隔的整组吞吐。

- 资格：50个duplicate／before终点均在`[1/1.03,1.03]`，所有角色逻辑服务和最短≥5ms。资格失败则其他时间结果仅诊断。smoke永不授予资格。
- 保护：每个after／before终点上界≤1.03，每个after／Rust终点上界≤1.10。旧20项及两个旧聚合、新26项及两个新聚合全部纳入。任何失败均报告，不以聚合覆盖单项，不豁免原来未计时的单列路径。
- 唯一smoke和唯一正式批次，不追加采样、重采、删离群值、换算法或看结果后改门槛。结果失败可引导后续独立优化；本批及以前证据全部保留。没有本轮新生产候选或必需新提速条件。

## 原生、资源与回放

新建before／after／Rust各O0/O2六库，实际完整静态Distance C ABI。Rust固定x86-64、opt-level=0／2、单codegen-unit、panic=abort，Sharpest固定x86-64及禁用更高CPU特性；明确比较范围，不把本批扩展到所有Rust配置。

每库保留完整262,864对UTF-16结果与独立二维DP对照，六库共1,577,184组；原C#262,864组完整值作补充。既有每库64保护页、20别名、8非法描述符独立进程（退出70）保持。每库46个实际IAT堆窗口验证全部新旧任务及预期值，另46个独立17B正控制，共276堆窗口／276正控制。校验请求／释放／realloc、请求字节及峰值、flags与结束存活，父版／当前逐项保持；新26项每次均4B请求／释放。该口径不含栈、allocator元数据或进程RSS。

`verify-prepared`和`verify`实际重执行六库的完整值、既有保护页／别名／非法描述符和全部46项堆窗口；时序只校验保存记录，不重新计时。校验完整来源／嵌套库存、输入编码、实际加载路径／导出RVA、宿主代码地址、PID／创建时间／CPU／QPC、所有排列、所有返回值和完整尾记录。Python -O同样有效。

```powershell
py -B -X utf8 benchmarks/fastenshtein/single-column/test_study.py
py -B -O -X utf8 benchmarks/fastenshtein/single-column/test_study.py
py -B -X utf8 benchmarks/fastenshtein/single-column/study.py prepare <before-cli/sharpest.dll> <after-cli/sharpest.dll> <new-prepared-dir>
py -B -X utf8 benchmarks/fastenshtein/single-column/study.py verify-prepared <prepared-dir>
py -B -X utf8 benchmarks/fastenshtein/single-column/study.py smoke <prepared-dir> <new-smoke-dir>
py -B -X utf8 benchmarks/fastenshtein/single-column/study.py run <prepared-dir> <new-formal-dir>
py -B -X utf8 benchmarks/fastenshtein/single-column/study.py verify <formal-dir>
```

输出目录必须新建，失败保留。独立归档逐项纳入plan声明的全部依赖，包含无扩展名LICENSE；从归档源码进行普通与-O实际回放并验证清单。历史回放先恢复独立归档，普通构建／测试不依赖本机历史产物。原始时序、二进制、日志、IR及归档不入Git，结果写docs。Rust级完整语言运行、总内存、GC补充、部署体积和编译速度仍待独立验收。
