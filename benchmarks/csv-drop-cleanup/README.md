# 晚期释放清理的完整 CSV 影响保护

这是对第238轮已采用编译器变化的事后影响检查，协议在本轮首次采样前冻结。它不是优化实施之前的资格，也不把集合微基准的收益扩展成CSV或整个语言已达标。

保留原CsvRowScan全部28项：ASCII／中文／转义／多行／64列／完整码元各两档、借用即时消费／拥有字段保存到EOF与Reset后消费，共24主项，另含2空输入和2错误前缀。每次调用完成外部输入复制、解析、每字段每码元折叠、Reset与最终释放。沿用原174组原始字段oracle、348种模式、O0/O2六库及实际堆模型；折叠消费完整字段，但i32哈希不是无碰撞证明。

四角色为before、其准确副本duplicate、after和合理优化的Rust SSE2。两份Sharpest输入模块完全相同，仅使用不同调用方提供的编译器。Rust仍是性能／内存主对照。Sharpest显式x86-64及禁用更高特性，Rust库使用既有x86-64基线和SSE2换行扫描；记录实际命令和工具身份，LLVM版本差异保留。

唯一正式批次7独立原生进程、CPU2、每项每角色8次单个完整调用预热、12逻辑样本。每角色Calls由输入长度独立固定：空输入4,194,304，否则ceil(8,388,608/长度)，向上取32倍数，限制在[32,4,194,304]。保留所有输入和Calls，不按测量结果调节。每角色分32块，16组四角色排列紧接反序；排列=(sample*16+pair+case+process)%24。跨12样本全部24排列各16次（含反序），位置与有向邻接平衡。四个完整输出缓冲区均衡轮换，每角色每物理缓冲区3次；128块结束后再校验和无损RLE，输入最终核对保持。

主时间是32个正QPC服务区间之和，保留计时开销及全部短块／离群值；所有间隙、整组跨度、CPU端点、实际加载／导出／宿主地址和完整输出保留。这不代表连续长窗口或包含间隔的整组吞吐。

每进程取12个配对log比中位数，跨7进程几何均值；main24、borrow12、owned12等权所属案例。28单项及3聚合每比较家族31终点，精确1,716组成／7^7权重bootstrap，每尾alpha=.05/31，各比较家族及上下尾不作联合覆盖声明。duplicate/before全部区间必须在[1/1.03,1.03]，所有逻辑角色服务和≥5ms，smoke不合格。资格失败时其余比例只作诊断，不重采、不删项或筛样。

保持原CSV时序保护：after/before全部单项及聚合上界≤1.03，after/Rust全部上界≤1.10；分别列出所有失败。取得嵌入资格且上界<1才声称该项改善。该轮没有新的生产优化；已有差距与真实退步分别记录并决定后续工作，不回写第238轮原始结论。

```powershell
py -B -X utf8 -m unittest discover -s benchmarks/csv-drop-cleanup -p 'test_*.py'
py -B -X utf8 -O -m unittest discover -s benchmarks/csv-drop-cleanup -p 'test_*.py'
py -B -X utf8 benchmarks/csv-drop-cleanup/study.py prepare <before-cli.dll> <after-cli.dll> <new-prepared-directory>
py -B -X utf8 benchmarks/csv-drop-cleanup/study.py verify-prepared <prepared-directory>
py -B -X utf8 benchmarks/csv-drop-cleanup/study.py smoke <prepared-directory> <new-smoke-directory>
# 完整语言门禁、值和真实资源核验均完成，并停止所有并行构建后，只执行一次正式批次。
py -B -X utf8 benchmarks/csv-drop-cleanup/study.py run <prepared-directory> <new-formal-directory>
py -B -X utf8 benchmarks/csv-drop-cleanup/study.py verify <formal-directory>
py -B -X utf8 -O benchmarks/csv-drop-cleanup/study.py verify <formal-directory>
```

prepare的oracle项目可能构建编译器依赖，因此编译器身份在先决构建后冻结，并逐个原生构建前后校验。输入模块必须已提交且工作区一致。正式批次前提交本协议，记录两套实际测试编译器及完整门禁。verify先核对准确库存／源码／策略，重新实际执行2,088原生任务及168个正常库堆窗口和168个17B正控制，然后离线核验已有时序；回放不会重新计时。归档可从冻结source树运行verify。普通克隆使用调用方提供的CLI构建新任务，不依赖历史产物；历史本轮复核需要恢复独立归档。

本轮不验收总RSS、GC补充比较、部署体积、编译速度或完整TinyCsvParser采用。过程文件、完整JSON、IR、反汇编、二进制和日志均保留在Git之外。
