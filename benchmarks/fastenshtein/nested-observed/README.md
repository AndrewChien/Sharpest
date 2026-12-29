# Fastenshtein 固定映射与执行观察协议（248）

本版本将第247轮已验证的任务内执行守卫接入完整原生载体。保留第243／244／245轮失败和第246／247轮原证据，不重跑相同旧协议；新的FSCH248A必须先提交，再执行唯一smoke和一次独立资格。只有资格通过才实施既定嵌套清理候选。Rust仍是性能、内存与实际代码主对照。

## 输入与执行设置

五角色为第247轮实际完整门禁CLI（Compiler SHA-256 aa804f086de0218bf4f32873426deda36cadba30652facd640939f9bc6d1075d）产生的当前before、逐字节相同的duplicate、pre240历史参考f21980、资格中准确当前／资格后候选after，以及显式Rust O2。新鲜门禁若因版本戳产生不同CLI，必须另记准确身份并核对实际代码，不能混称已进入本资格。原正常八库和25份固定映像均执行完整值／保护页／别名／非法输入／校准堆检查；固定映像从正常库按第245轮不变规则重新派生，七个原生映射与七个占用槽进程检查实际地址／导出／返回值和无备用加载。

准备须提供第247轮完整42进程已知控制，独立清单SHA-256固定为8146ab95d3fa482927433703e2a80bd0860cc54218626bde7592331f9558806b；逐字节核对全部控制输入、源码、主机和实际启动记录，重新只读验证全部控制通过。准确批次随新prepared一起冻结；控制通过不授予编译器资格。

使用共享execution-observer/execution.rs，固定guarded配置：ABOVE_NORMAL_PRIORITY_CLASS（0x8000）、线程配置相对优先级2、线程动态boost禁用、group0／mask4。只变更专用进程／线程；多组系统或CPU2不允许在变更前拒绝。normal控制不参与挑选配置。本协议只承诺实际设置读回和恢复，不承诺瞬时动态调度优先级、独占CPU或波动已消除。

主机记录原始／applied设置，每加载阶段的BeforeLoad／AfterWarmup／AfterUnload快照，以及每个完整240块窗口的Start／End快照。所有API观察都在计时块和完整窗口之外；不在计时块中序列化或读回。快照QPC包围实际API读取，保留真实PID／TID、当前CPU、优先级／boost／亲和性、线程／进程四FILETIME字段与QueryThreadCycleTime原始周期。活进程／线程ExitTime不作解释；快照不是原子采样，不把周期换算为时间。

读回要求完整快照、单调计数／创建身份、实际配置与CPU2、快照完整包围计时窗口、内层CPU区间在外层计数区间内、原阶段次序和最终卸载。成功尾标记必须位于实际恢复全部原配置之后；恢复允许瞬时CPU编号改变，配置必须准确相同。缺失恢复、伪造优先级或快照进入计时窗口均拒绝。阶段记账包含加载／预热／校验／序列化／卸载，只作描述；每个任务和所有有符号wall−CPU差值都保留，不删除、截零或校正墙钟。

## 保持的完整任务与门槛

全部46项UTF-16输入、答案、Calls及main17／all20／single26／all46共50终点保持；Calls沿用既有值并已向上取整到48，无重新校准。七独立进程×五阶段×五样本，每阶段完整预热8次，五角色循环访问0x200000000000起间隔16MiB的相同五固定地址各一次，每阶段逆序卸载。无换址、加载重试或手工映射。smoke仅一进程／一阶段／一样本，永不合格。

每完整组48块／角色，24个规范排列／逆序对、五缓冲轮换，全部返回值在240块完成后验证／RLE。完整C ABI任务包含分配／释放、算法和写出。正式批次保持8,050窗口／1,932,000块／32,335,422,000完整计时返回值。

统计继续以完整48块墙钟服务和计算每阶段五个配对log比中位数、五阶段等权均值，再做七进程统计及精确1716组合／7^7权重bootstrap，每尾alpha=.05/50分别控制每比较50终点。不用CPU、周期、块中位数或阶段筛选替代墙钟；不把35阶段当35独立进程，不声称六比较联合覆盖。

- 独立资格及候选内嵌控制：全部50个duplicate／before区间都在[1/1.03,1.03]，每逻辑角色服务和至少5ms、全部实际固定地址及卸载／设置／恢复检查通过。任一失败阻断生产实现和候选准备／计时，保留全部记录，无重采或放宽。
- 候选保护：after／before及after／reference全部上界≤1.03，after／Rust全部上界≤1.10，single26 after／before上界严格<.95；完整语言／原生／资源及准确CSV／集合填充COFF保护通过才采用。任一失败撤回生产候选，保留功能回归与所有证据。
- 候选机制保持原前瞻范围：直接可空drop调用者的循环外不变分支，两后继均回到条件块，恰一分支区域含内层回路；仅新选中的该结构运行既定LLVM unswitch／LICM／标量清理管线。原纯循环和append管线保持，合法性由LLVM证明，无基准名称选择或新增别名假定。

## 运行与重放

```powershell
py -B -X utf8 benchmarks/fastenshtein/nested-observed/test_study.py
py -B -O -X utf8 benchmarks/fastenshtein/nested-observed/test_study.py
# 提交并冻结协议后；三个CLI与控制均需准确归档输入。
py -B -X utf8 benchmarks/fastenshtein/nested-observed/protocol.py prepare <current/sharpest.dll> <reference/sharpest.dll> <current/sharpest.dll> <known-controls> <new-prepared>
py -B -X utf8 benchmarks/fastenshtein/nested-observed/protocol.py smoke <prepared> <new-smoke>
py -B -X utf8 benchmarks/fastenshtein/nested-observed/protocol.py qualify <prepared> <new-qualification>
py -B -X utf8 benchmarks/fastenshtein/nested-observed/protocol.py verify <qualification>
# 仅独立资格通过后，实施并验证候选，再执行：
py -B -X utf8 benchmarks/fastenshtein/nested-observed/protocol.py rebuild <qualification> <candidate/sharpest.dll> <new-candidate-prepared>
py -B -X utf8 benchmarks/fastenshtein/nested-observed/protocol.py run <qualification> <candidate-prepared> <new-candidate>
```

重放完整验证会重新执行非计时的八库／25固定映像功能与资源检查，只读原时序，不新增采样。原始文件只保存在本机忽略目录，历史重放先恢复独立归档；普通源码编译／回归不依赖本机历史。结果仅适用于此guarded配置和五个预定实际映射，不能推广为所有部署、总RSS、GC补充、部署体积、编译速度或完整语言已达标。
