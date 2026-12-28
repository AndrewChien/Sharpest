# Fastenshtein 嵌套循环清理候选

第242轮补测发现：26个单列任务聚合相对旧参考退步约13%，16单项与1聚合未通过保护。本协议保持旧失败，先提交协议，再取得独立资格，之后才允许修改生产实现。Rust仍为主对照。

不计时LLVM诊断先确认：旧完整循环管线恢复旧COFF，同时失去当前通用路径收益；特化后重新运行LICM能提升单列循环的临时值，并使比较成为select。含额外instcombine的部分诊断触发LLVM fixpoint错误，原日志保留，不用于生产。候选限定为直接可空drop调用者中，循环不变条件的两条分支均回到条件块、且恰有一条分支区域包含内层回路的结构。已有纯计算循环选择及append管线保持；新增结构使用`function(loop-mssa(simple-loop-unswitch<nontrivial>,licm),instsimplify,correlated-propagation,simplifycfg,loop-mssa(licm),simplifycfg)`。LLVM证明合法性，不增加别名假设，不按基准名称选函数。

五个角色同进程：before为第242轮准确当前编译器cd799a，duplicate为其原生DLL准确副本，reference为第240轮前完整清理编译器f21980，after为候选，rust为显式O2主对照。资格阶段after使用准确before CLI闭包。这样同时保护当前通用路径和旧单列路径；不能跨批相减估计改善。

完整保留第242轮46项输入／答案、main17／all20／single26／all46及每比较50终点。Calls在新观察前向上取40倍数，增量严格小于40，不按观测时间调整。7个顺序独立进程、15样本、8次单调用预热、CPU2，每角色40块，20排列／逆序对；15样本覆盖120种五角色排列各5次，每个位置与有向邻接均衡。五个完整返回值缓冲区轮换，每角色每区3次；最大每区33,554,560B，共167,772,800B。完整任务含分配／释放与输出写入；200块之后才校验所有输出、RLE和写记录。

统计为每进程15样本40块服务和的配对log比中位数，跨7进程几何平均，精确1716组合／7^7权重bootstrap，每尾alpha=.05/50分别控制各比较。服务和不等于整组吞吐。不重采、删离群值或豁免失败；一批smoke、一批独立资格、一批候选。资格失败阻断生产实现、候选准备及采样。smoke永不合格。

- 资格：全部50个duplicate／before区间在[1/1.03,1.03]，所有角色最短逻辑服务和≥5ms。资格中当前／reference等保护失败保留为基线诊断，不授予候选资格。
- 候选：after／before及after／reference全部50终点上界≤1.03；after／Rust全部50上界≤1.10；另要求single26 after／before上界<0.95。任何失败阻断采用，撤回生产候选并保留功能回归。
- 实际代码硬门槛：完整CSV两profile COFF保持当前已采用字节；集合填充两profile Sharpest COFF保持第238轮已采用字节，Rust库保持。完整语言、原生全值、资源检查通过后才能采样候选。其余受影响示例逐项审查，不把功能测试当广泛时序验收。

before／reference／after／Rust各O0、O2八库完成每库262,864对完整UTF-16结果、64保护页、20别名、8非法描述符进程，以及46实际堆窗口和46独立17B正控制。八库共2,102,912完整原生结果、512保护页、160别名、64非法进程、368堆窗口／368正控制。原始C#262,864完整保存值补充。全部堆请求／释放指标保持；payload不等于进程RSS。

```powershell
py -B -X utf8 benchmarks/fastenshtein/nested-cleanup/test_study.py
py -B -O -X utf8 benchmarks/fastenshtein/nested-cleanup/test_study.py
py -B -X utf8 benchmarks/fastenshtein/nested-cleanup/protocol.py prepare <current/sharpest.dll> <reference/sharpest.dll> <current/sharpest.dll> <new-prepared>
py -B -X utf8 benchmarks/fastenshtein/nested-cleanup/protocol.py smoke <prepared> <new-smoke>
py -B -X utf8 benchmarks/fastenshtein/nested-cleanup/protocol.py qualify <prepared> <new-qualification>
py -B -X utf8 benchmarks/fastenshtein/nested-cleanup/protocol.py verify <qualification>
# 资格通过后实施，完整门禁与实际代码／资源硬门槛通过后采样。
py -B -X utf8 benchmarks/fastenshtein/nested-cleanup/protocol.py rebuild <qualification> <candidate/sharpest.dll> <new-candidate-prepared>
py -B -X utf8 benchmarks/fastenshtein/nested-cleanup/protocol.py run <qualification> <candidate-prepared> <new-candidate>
py -B -X utf8 benchmarks/fastenshtein/nested-cleanup/protocol.py verify <candidate>
```

重建只替换候选两库，保持资格阶段全部before／reference／Rust／宿主／输入准确字节。普通与-O从仓库、冻结树、独立归档回放，完整值／堆实际重执行，原时序不重采。冻结逐项包含plan全部依赖与LICENSE，保留失败。历史回放须恢复独立归档；普通源码构建不依赖旧批次。二进制、原始记录与日志不入Git，结果写docs。总RSS、GC补充、部署体积、编译速度及完整语言目标继续独立验收。
