# Fastenshtein 五角色固定映射协议

第244轮证明：循环加载次序和全部卸载成功不能保证实际地址均衡。本协议保留旧失败，先以不计时的原生完整任务和地址冲突控制验证固定映射，再提交协议，最后才执行唯一smoke／独立资格。Rust仍是运行性能、内存和实际代码主对照。

五角色为当前完整门禁CLI（第244轮Compiler `7412d8`）、其DLL逐字节重复对照、pre240历史参考（`f21980`）、资格中准确当前CLI／资格通过后才允许的候选，以及显式Rust O2。沿用全部46项UTF-16输入、答案、Calls和main17／all20／single26／all46共50终点；不根据新观察调整Calls。

原始正常DLL保持。仅为测试载体，从每个O2库逐字节派生五份固定映像：基址为`0x200000000000`、`0x200001000000`、`0x200002000000`、`0x200003000000`、`0x200004000000`，间隔16MiB。仅改ImageBase、校验和、固定加载标志、重定位目录及其逐项声明的DIR64绝对指针；保留全部节的RVA、位置、长度和原始重定位字节。未知重定位、重叠目标、外部指针、签名输入或过大映像均拒绝。验证器从原始正常DLL重新派生并比较全部字节，不信任更新后的库存或回执。

使用Windows加载器，无手工映射。所有角色包括Rust都必须实际加载到预定地址；地址不可用直接失败，没有换址或重试。准备及每次重放真实执行7个五阶段加载进程，检查8,050个完整任务返回值和卸载；另7个进程预留每个目标地址，对25份映像共175次加载要求失败。该检查不记录性能耗时。

正式批次为7个顺序独立原生进程×5加载阶段×5样本。五角色按`(process+epoch)%5`循环加载，阶段内按加载位置选择固定映像；每角色恰好访问相同五地址各一次。每阶段完整预热8次，阶段末逆序卸载并检查全部句柄归零。格式`FSCH245A`保存实际模块基址、导出地址、路径、加载顺序、进程／线程、CPU、时钟及卸载记录，实际地址必须等于固定槽。smoke只有1进程／1阶段／1样本，永不合格。

每样本保留48块／角色、240块／组及五个完整输出缓冲区；规范排列／逆序对公式仍为`(sample*24+pair+case+process)%60`。每阶段5样本遍历120种排列各2次、各角色位置和有向邻接各48次，五缓冲每角色各用一次。所有返回值在240块结束后才校验和序列化。完整C ABI任务包括分配／释放、算法及写出。每角色Calls合计36,954,768、最大8,388,624；固定正式批次1,932,000块、32,335,422,000完整计时返回值，五缓冲共167,772,480B。

统计以进程为单位：每阶段5个配对服务和log比中位数，五阶段等权均值，再跨7进程几何平均；精确1716组合／7^7权重bootstrap，每尾alpha=.05/50分别控制每种比较50终点。聚合按任务等权，不把35阶段当成35个独立进程，不声称六比较联合覆盖。

- 资格：全部50个duplicate／before区间须在[1/1.03,1.03]，全部逻辑角色服务和≥5ms、固定实际映射和卸载检查通过。失败阻断生产实现、候选准备和计时；保留全部记录，不删离群值、不重采、不放宽门槛。资格中的历史参考／Rust保护标记仅作基线诊断。
- 候选：独立资格与内嵌控制通过，after／before及after／reference全部上界≤1.03、after／Rust全部上界≤1.10，另要求single26 after／before上界<0.95；完整语言／原生／资源门禁与已采用CSV／集合填充COFF保护通过。任一失败阻断采用，撤回生产候选，保留功能回归。
- 机制沿用243／244前瞻范围：直接可空drop调用者中，循环外不变条件的两后继均回到条件块，且恰一后继区域含内层回路。新增选择只运行`function(loop-mssa(simple-loop-unswitch<nontrivial>,licm),instsimplify,correlated-propagation,simplifycfg,loop-mssa(licm),simplifycfg)`。原纯计算回路／append管线保持，由LLVM证明合法性，不按基准名称选择，不增加别名假设。

原始八库仍检查2,102,912完整原生值、512保护页、160别名、64非法进程、368堆窗口及368独立17B正控制。25份固定O2映像额外检查6,571,600完整原生值、1,600保护页、500别名、200非法进程、1,150堆窗口及1,150正控制；全部正常任务堆指标须与对应原始DLL完全一致。原C#完整值只作补充。

```powershell
py -B -X utf8 benchmarks/fastenshtein/nested-fixed/test_study.py
py -B -O -X utf8 benchmarks/fastenshtein/nested-fixed/test_study.py
py -B -X utf8 benchmarks/fastenshtein/nested-fixed/protocol.py prepare <current/sharpest.dll> <reference/sharpest.dll> <current/sharpest.dll> <new-prepared>
py -B -X utf8 benchmarks/fastenshtein/nested-fixed/protocol.py smoke <prepared> <new-smoke>
py -B -X utf8 benchmarks/fastenshtein/nested-fixed/protocol.py qualify <prepared> <new-qualification>
py -B -X utf8 benchmarks/fastenshtein/nested-fixed/protocol.py verify <qualification>
# 独立资格通过后才实施候选；语言与实际代码门禁通过后才计时。
py -B -X utf8 benchmarks/fastenshtein/nested-fixed/protocol.py rebuild <qualification> <candidate/sharpest.dll> <new-candidate-prepared>
py -B -X utf8 benchmarks/fastenshtein/nested-fixed/protocol.py run <qualification> <candidate-prepared> <new-candidate>
```

结果仅适用于五个预定映射位置的完整任务服务和，不代表所有ASLR部署位置或含间隔的吞吐，也不证明实际地址是旧失败的唯一原因。生产程序的链接和加载策略保持原样。请求payload／HeapSize不是总RSS；GC补充、部署体积、编译速度和完整语言目标继续独立验收。原始产物只在忽略目录，历史重放须恢复独立归档；所有协议依赖和LICENSE一并冻结，普通构建不依赖旧产物。
