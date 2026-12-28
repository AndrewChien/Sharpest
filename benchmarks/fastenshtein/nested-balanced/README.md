# Fastenshtein 四阶段加载均衡协议

第243轮独立资格有两个相同DLL控制失败，保留原始失败，不重跑其协议。旧记录显示部分进程内存在持续偏差；不计时加载观察证明四个Sharpest模块可以轮换同一组实际地址，但未证明加载位置是唯一噪声原因。本协议在生产修改与任何新计时前提交，用独立新批次验证测量是否合格。Rust仍是主要目标。

保留第242轮46个准确UTF-16输入／答案及main17、all20、single26、all46共50终点。Calls在观察前向上取48倍数，增量严格小于48，不按新观测调预算。before为第243轮完整门禁准确CLI（Compiler c988b5），duplicate是其DLL逐字节副本，reference为pre240完整清理CLI（f21980），after在资格阶段使用准确before闭包，Rust为显式O2完整任务。

7个顺序独立进程，各4个加载阶段、每阶段5样本。四个Sharpest角色循环轮换加载位置，Rust每阶段最后加载；阶段结束逆序FreeLibrary，核验五个实际GetModuleHandleW均为0。正式资格及候选额外要求：每进程四个Sharpest角色各自恰好访问同一组四个实际模块基址；仅有均衡加载顺序不足以通过。每阶段重新预热8次完整单调用，加载／卸载／预热不计时。smoke只1进程／1阶段／1样本，永不合格。

每角色每逻辑样本48块、每组240块。24个规范排列／逆序对，索引`(sample*24+pair+case+process)%60`；每阶段5样本覆盖全部120排列各2次，角色位置和有向邻接各48次。五个完整输出缓冲轮换，每角色每阶段恰用每区一次，240块结束后才验证全部输出、RLE和序列化。完整C ABI任务包含算法、每次分配／释放和返回值写入。

每角色Calls合计36,954,768，最大8,388,624；五缓冲合计167,772,480B。完整正式批次固定1,545,600块、25,868,337,600个完整计时返回值，不按新观察改变预算。

每进程先分别求四阶段各5个配对log比中位数，再对四阶段等权求均值；跨7进程几何平均。精确1716组合／7^7权重bootstrap，每尾alpha=.05/50分别控制每种比较的50终点。聚合保持case等权，不声称六种比较联合覆盖；服务和不等于含间隔的整组吞吐。保留所有样本、长尾与失败，不删离群值。

- 资格：全部50个duplicate／before区间在[1/1.03,1.03]，所有逻辑角色服务和≥5ms，且实际四地址覆盖及卸载检查通过。失败阻断生产实现、候选准备和计时，不重采或放宽门槛。资格中的历史参考／Rust保护仅作基线诊断。
- 候选：上述资格及内嵌控制通过；after／before和after／reference全部上界≤1.03，after／Rust全部上界≤1.10，另要求single26 after／before上界<0.95。完整语言／原生／资源门禁通过，CSV两profile和集合填充已采用Sharpest COFF逐字节保持。任何失败阻断采用，撤回生产候选并保留功能回归。
- 候选机制保持243前瞻范围：直接可空drop调用者中，循环外不变条件的两后继均回到条件块，且以该块为边界恰一后继区域含内层回路。新增选择仅运行`function(loop-mssa(simple-loop-unswitch<nontrivial>,licm),instsimplify,correlated-propagation,simplifycfg,loop-mssa(licm),simplifycfg)`；原纯计算回路／append管线保持，由LLVM证明合法性，不按模块名称选择，不增加别名假设。

八库（before／reference／after／Rust各O0、O2）每库262,864完整结果，加保护页、别名、非法描述符及46实际堆窗口／46独立17B正控制。共2,102,912原生结果、512保护页、160别名、64非法进程、368堆窗口／368正控制。原C#262,864保存值作补充。实际请求payload不等于进程RSS。

```powershell
py -B -X utf8 benchmarks/fastenshtein/nested-balanced/test_study.py
py -B -O -X utf8 benchmarks/fastenshtein/nested-balanced/test_study.py
py -B -X utf8 benchmarks/fastenshtein/nested-balanced/protocol.py prepare <current/sharpest.dll> <reference/sharpest.dll> <current/sharpest.dll> <new-prepared>
py -B -X utf8 benchmarks/fastenshtein/nested-balanced/protocol.py smoke <prepared> <new-smoke>
py -B -X utf8 benchmarks/fastenshtein/nested-balanced/protocol.py qualify <prepared> <new-qualification>
py -B -X utf8 benchmarks/fastenshtein/nested-balanced/protocol.py verify <qualification>
# 独立资格通过后才能修改生产；完整门禁与实际代码保护通过后才计时。
py -B -X utf8 benchmarks/fastenshtein/nested-balanced/protocol.py rebuild <qualification> <candidate/sharpest.dll> <new-candidate-prepared>
py -B -X utf8 benchmarks/fastenshtein/nested-balanced/protocol.py run <qualification> <candidate-prepared> <new-candidate>
py -B -X utf8 benchmarks/fastenshtein/nested-balanced/protocol.py verify <candidate>
```

仓库／冻结树／独立归档双模式实际重执行完整原生值与资源，只回放原时序。逐项冻结plan全部依赖，包括LICENSE，保留失败。历史回放先恢复独立归档，普通源码构建不依赖旧批次。Git只提交必要源码／配置／文档；原始采样、日志、二进制及一次性脚本留在忽略目录。总内存、GC补充、部署体积、编译速度及完整语言目标继续独立验收。
