# Fastenshtein 逐任务原生进程内存

对现有完整 46 项 UTF-16 任务逐项观察 Rust 主对照、当前 Sharpest 和空载 control。同一原生 Rust 宿主，每个任务／角色独立启动 7 个进程，共 966 进程；每进程只保留这一项输入的原始文件、两份码元向量及 40 个标量结果槽，不保留全部语料池。保留完整 20 项既有任务与 26 项单列任务，包括空输入、非对称输入及未配对代理码元。

每进程先执行 8 次预热，再执行 32 次完整 C ABI 调用，逐个核对完整返回值并检查输入未变；control 保留同样输入和结果槽，槽中哨兵必须保持，不加载目标 DLL。原计时协议的 Calls 原值仅作元数据保留，本内存协议不执行其 Calls 数量。固定六种角色排列按任务／进程编号轮换，每任务 7 组中有一组排列重复；保留全部顺序和结果。

```powershell
dotnet build Sharpest.sln -c Release --no-restore -t:Rebuild
py -B -X utf8 benchmarks/fastenshtein/task-memory/test_study.py
py -B -O -X utf8 benchmarks/fastenshtein/task-memory/test_study.py
py -B -X utf8 benchmarks/fastenshtein/task-memory/study.py prepare src/Sharpest.Cli/bin/Release/net10.0/sharpest.dll artifacts/task-memory-prepared
py -B -X utf8 benchmarks/fastenshtein/task-memory/study.py run artifacts/task-memory-prepared artifacts/task-memory-run
py -B -X utf8 benchmarks/fastenshtein/task-memory/study.py verify artifacts/task-memory-run
py -B -O -X utf8 artifacts/task-memory-run/prepared/source/benchmarks/fastenshtein/task-memory/study.py verify artifacts/task-memory-run
# 实际重放冻结 DLL 的非内存采样功能／资源检查，输出使用临时目录：
py -B -X utf8 benchmarks/fastenshtein/task-memory/study.py replay artifacts/task-memory-run/prepared
```

prepare 从当前源码构建，不需要历史档案。保存准确 CLI、源码、工具版本、O0/O2 双方实际 DLL／对象／IR，以及独立既有 oracle 的 1,051,456 个完整返回值、256 个保护页、80 个别名、32 个非法输入进程、184 个实际堆窗口和 184 个 17B 正控制。功能和 IAT 观察使用 .NET 10.0.10 宿主，均在内存观察前完成。原生内存宿主的六项测试包含独立测试进程中的 16 MiB 提交／触页／释放正校准；另以两个实际进程检查 Sharpest/Rust 的故意错误预期被拒绝，并复核所有准备命令的退出状态。正式内存进程不执行该校准或错误控制。

prepare 和 run 都要求新目录。prepare 冻结完整构建输入、规则和校验器；run 复制冻结准备包后顺序执行唯一一批观察，保留实际启动参数、PID／创建身份、宿主／DLL 路径和导出地址、完整返回值、输入与卸载检查。开始观察后不修改输入或规则，不删项、不因结果重采。所有原始产物仅进入忽略目录。

记录 BeforeRead、AfterRead、AfterLoad、AfterWarmup、AfterWork、AfterUnload 六阶段，用 QPC 区间包围每次 API 读取；序列化和写报告在最后快照之后。`K32GetProcessMemoryInfo/PROCESS_MEMORY_COUNTERS_EX` 的 WorkingSet 是 Windows 当前工作集，PrivateUsage 是私有提交，PeakCommit 对应原始 PeakPagefileUsage；累计页错误和两个生命周期峰值按原值保存。生命周期峰值截至卸载快照，包含启动／加载／预热，不是工作区间独立峰值或包含最终报告 I/O 的完整进程峰值。输入保留的文件及向量 capacity 字节单独记录，不等于分配器内部占用。

verify 逐文件核对冻结字节并只读重算全部 46 项／全部阶段的七值、min／median／max，以及逐配对 Sharpest−Rust 的有符号差额；不执行 DLL，也不新增内存观察。PID 允许系统合法复用，以 PID 加进程创建时刻判定独立身份。replay 才实际重新执行冻结 DLL 的上述功能／资源检查，不重新采样进程内存。后续源码变化后请用归档中的 source 校验器；恢复旧批次须先恢复独立归档，普通克隆不包含原始证据。

结果是指定 Windows x64 配置的描述性分布，不做跨进程空载相减，不把小额差值归因于库本身；工作集也包含宿主、共享页、加载器及分配器缓存。保留 control、负差额和所有任务，不设总体内存达标门槛，不推断 allocator 存活堆、调用内瞬时峰值、吞吐、GC 补充或编译速度。新工具和原生数据验证不能代替完整语言回归；本协议明确记录没有重新执行完整编译器门禁。
