# 结构选择的晚期循环清理

第240轮前瞻协议。先完成无计时的固定IR调查，再提交本协议、运行一次独立资格；资格通过前不修改生产实现、不构建或计时新候选。第239轮CSV父版保护失败仍保留。Rust继续是主对照。

候选仅改变晚期可空drop展开后的工作选择：具有循环不变条件、且某个分支能沿纯计算CFG路径回到该条件块的直接调用者，使用现有完整循环管线；其余直接调用者只运行instsimplify、correlated-propagation、simplifycfg。该条件只选择LLVM工作，不重写用户循环、不构造容量／别名假设。既有动态文本append管线、分配、所有权、外部输入和ABI保持。

完整保留原28项CSV、31终点、Calls、7进程、12样本、32块、四角色排列／反序与缓冲轮换、全返回值、堆模型、统计和门槛。before为第238轮优化前编译器、duplicate是它的准确副本；资格after为当前已采用编译器，候选after为新版本。独立资格只接受全部duplicate/before区间在[1/1.03,1.03]且每逻辑服务和≥5ms；当前版本对优化前版本的保护失败完整记录为基线诊断，不能称为新候选通过。

只运行一次资格和一次候选，不重采或调整输入。资格失败阻断生产实现、rebuild、候选输出与采用，smoke永远不合格。候选只能在完整语言门禁、所有真实值／资源和实际代码核验后计时。候选after/before全部单项及聚合上界≤1.03，after/Rust全部上界≤1.10；任何失败都阻断采用，不能用几何平均、测量资格或代码相同豁免。

另有两个实际代码硬门槛：CSV的O0/O2完整COFF对象恢复为优化前版本；集合填充的六份O0/O2正常／Rust／Rust观察库与已采用版本逐字节相同，保留第238轮已取得的集合收益和资源证据。相同二进制不声称新增集合速度收益；CSV仍必须重新通过所有计时保护。其他受影响模块逐项审查实际代码，完整功能门禁不能当作它们的时序验收。

transport复用私有加载的`csv-drop-cleanup/study.py`实例，仅配置本轮来源与时间线；旧文件和第239轮冻结证据不修改。原生宿主沿用准确的CSCH239A传输格式。外层显式区分smoke／qualification／candidate，分别报告eligible和timing_passed；后者只证明计时门槛，完整采用还须核对语言／代码硬门槛，不能称为自动完成全部验收。载荷解析、全值复核和统计代码保持。候选rebuild只重新构建两份Sharpest after库，沿用资格内准确before／Rust／宿主和同一套原始oracle，重新执行完整值／堆验证。候选输出／采样前先核对rebuild所属资格、准确原生输入和源码；资格前后检查全部生产源码，包括未跟踪文件。

```powershell
py -B -X utf8 -m unittest discover -s benchmarks/drop-cfg -p 'test_*.py'
py -B -X utf8 -O -m unittest discover -s benchmarks/drop-cfg -p 'test_*.py'
py -B -X utf8 benchmarks/drop-cfg/protocol.py prepare <before-cli.dll> <current-cli.dll> <new-prepared>
py -B -X utf8 benchmarks/drop-cfg/protocol.py smoke <prepared> <new-smoke>
py -B -X utf8 benchmarks/drop-cfg/protocol.py qualify <prepared> <new-qualification>
py -B -X utf8 benchmarks/drop-cfg/protocol.py verify <qualification>
# 取得资格后才实施；完整语言／值／资源与两项代码硬门槛通过后计时。
py -B -X utf8 benchmarks/drop-cfg/protocol.py rebuild <qualification> <candidate-cli.dll> <new-candidate-prepared>
py -B -X utf8 benchmarks/drop-cfg/protocol.py run <qualification> <candidate-prepared> <new-candidate>
py -B -X utf8 benchmarks/drop-cfg/protocol.py verify <candidate>
py -B -X utf8 -O benchmarks/drop-cfg/protocol.py verify <candidate>
```

普通克隆用调用方提供的CLI生成新证据；历史回放先恢复独立归档。从冻结source树运行verify并重复-O，值／堆会实际执行DLL，时序只回放记录。Windows x64／本机CPU2、.NET10.0.10、Sharpest LLVM20.1.2和Rust工具身份全部记录。总RSS、GC补充比较、部署体积、编译速度和完整语言目标仍未验收。过程文件及二进制只保存于Git之外。
